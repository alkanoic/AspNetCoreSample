"""設計書の判定表(DT)の行・不変条件(INV)・具体例(EX)の行と、テストケースの対応を照合する。

テストには、確かめる行をそのままコメントで書く。行を足したときだけでなく、条件や結果を変えたときも検出できる。
    // DT-WRK-002: 下書き | N | 不可 | WRK-E012
    [Fact]
不変条件も同じ書き方で、設計書の文をそのまま書く。
    // INV-WRK-001: 実績が参照する予定は、確定している
具体例の表も同じ書き方にする。「理由」の列は書かない。表に前提があれば、前提も 1 行として書く。
    // EX-WRK-002: 前提: 4 月 1 日に 22:00〜29:00 の予定があるとき
    // EX-WRK-002: 5:00〜12:00 | 登録できる
更新に共通の決まりは、当てはまる操作ごとに書く。
    // OP-WRK-002/COM-UPD-002-02: ROW_VERSION に 1 を加える
操作の業務ルールは、front matter に rule-tests: required を書いた塊だけ、箇条書きの文ごとに書く。
    // OP-WRK-011: 勤務日の新しい順に並べる
"""

from __future__ import annotations

from dataclasses import dataclass
from pathlib import Path
import re

from .parser import DT_DEFINITION, ERROR_CODE, extract_tables

ROW_COMMENT = re.compile(r"^\s*//\s*((?:DT|INV|EX)-[A-Z0-9]+-\d+|OP-[A-Z0-9]+-\d+(?:/COM-[A-Z0-9]+-\d+-\d+)?):\s*(.*?)\s*$")
# 判定表への参照だけの行。判定表の行ごとにテストと照合するため、業務ルールの文としては数えない
DECISION_REFERENCE = re.compile(r"[^。]*判定: DT-[A-Z0-9]+-\d+")
INVARIANT_HEADING = "## 不変条件"
INVARIANT = re.compile(r"^- (INV-[A-Z0-9]+-\d+): (\S.*?)\s*$")
INVARIANT_ID = re.compile(r"\bINV-[A-Z0-9]+-\d+\b")
EXAMPLE_HEADING = re.compile(r"^\*\*(?:(EX-[A-Z0-9]+-\d+) )?具体例\*\*(?:\((.+)\))?\s*$")
EXAMPLE_REASON = "理由"
EXAMPLE_PREMISE = "前提: "
EXAMPLE_VALUE = re.compile(r"[0-9A-Za-z][0-9A-Za-z:-]*")
TEST_ATTRIBUTE = re.compile(r"^\s*\[(?:Fact|Theory|InlineData)\b")
SKIPPED = re.compile(r"\bSkip\s*=")

Row = tuple[str, ...]


@dataclass(frozen=True)
class TestCase:
    path: Path
    line: int
    dt_id: str
    row: Row
    # 対応するテストのソース。InlineData の場合は、ほかの InlineData の行を含まない。テストがなければ None
    body: str | None
    skipped: bool


def format_row(dt_id: str, row: Row) -> str:
    return f"// {dt_id}: {' | '.join(row)}"


def error_codes(text: str) -> set[str]:
    return {match.group(0) for match in ERROR_CODE.finditer(text)}


def parse_decision_tables(text: str) -> dict[str, list[Row]]:
    """**DT-xxx-nnn 名前** の直後にある表の行を返す。"""
    return {dt_id: rows for dt_id, (_, rows) in parse_decision_tables_with_headers(text).items()}


def _following_table(lines: list[str], index: int) -> list[str]:
    """index の行の直後にある表の行。間に空行以外があれば、表はないとみなす。"""
    block: list[str] = []
    for following in lines[index + 1:]:
        if following.startswith("|"):
            block.append(following)
        elif block or following.strip():
            break
    return block


def parse_decision_tables_with_headers(text: str) -> dict[str, tuple[list[str], list[Row]]]:
    tables: dict[str, tuple[list[str], list[Row]]] = {}
    lines = text.splitlines()
    for index, line in enumerate(lines):
        if not (match := DT_DEFINITION.match(line)):
            continue
        extracted = extract_tables("\n".join(_following_table(lines, index)))
        tables[match.group(1)] = (
            (extracted[0][0], [tuple(row.values()) for row in extracted[0][1]]) if extracted else ([], [])
        )
    return tables


def parse_invariants(text: str) -> tuple[list[tuple[str, str]], list[str]]:
    """不変条件の節の (ID, 文) と、書式に合わない箇条書きを返す。"""
    invariants: list[tuple[str, str]] = []
    invalid: list[str] = []
    in_section = False
    for line in text.splitlines():
        if line.startswith("## "):
            in_section = line.strip() == INVARIANT_HEADING
        elif in_section and line.startswith("- "):
            if match := INVARIANT.match(line):
                invariants.append((match.group(1), match.group(2)))
            else:
                invalid.append(line)
    return invariants, invalid


def parse_examples(text: str) -> tuple[list[tuple[str, list[Row]]], list[str]]:
    """**EX-xxx-nnn 具体例**(前提) の直後にある表の (ID, 行) と、書式に合わない行を返す。"""
    examples: list[tuple[str, list[Row]]] = []
    invalid: list[str] = []
    lines = text.splitlines()
    for index, line in enumerate(lines):
        if not line.startswith("**") or "具体例**" not in line:
            continue
        match = EXAMPLE_HEADING.match(line)
        if match is None or match.group(1) is None:
            invalid.append(line)
            continue
        extracted = extract_tables("\n".join(_following_table(lines, index)))
        rows = [
            tuple(value for header, value in row.items() if header != EXAMPLE_REASON)
            for row in (extracted[0][1] if extracted else [])
        ]
        if rows and match.group(2):
            rows.insert(0, (EXAMPLE_PREMISE + match.group(2),))
        examples.append((match.group(1), rows))
    return examples, invalid


def missing_example_values(row: Row, body: str) -> list[str]:
    """具体例の最初の列の値(時刻・番号)のうち、テストに書かれていないもの。コメントだけを直した場合を見つける。"""
    if row[0].startswith(EXAMPLE_PREMISE):
        return []  # 前提は準備の処理で作るため、値の書き方が決まらない
    code = "\n".join(line for line in body.splitlines() if not line.lstrip().startswith("//"))
    return [
        value
        for value in dict.fromkeys(EXAMPLE_VALUE.findall(row[0]))
        if not re.search(rf"(?<![0-9A-Za-z:]){re.escape(value)}(?![0-9A-Za-z:])", code)
    ]


def invariant_row(sentence: str) -> Row:
    """テストのコメントと比べられるように、判定表の行と同じ形にする。"""
    return tuple(cell.strip() for cell in sentence.split("|"))


def parse_rules(section: str) -> list[Row]:
    """操作の「業務ルール」の節の箇条書きを、テストのコメントと比べられる形で返す。"""
    sentences = [line[2:].strip() for line in section.splitlines() if line.startswith("- ")]
    return [invariant_row(sentence) for sentence in sentences if not DECISION_REFERENCE.fullmatch(sentence)]


def parse_test_cases(path: Path, text: str) -> list[TestCase]:
    lines = text.splitlines()
    cases: list[TestCase] = []
    for index, line in enumerate(lines):
        if not (match := ROW_COMMENT.match(line)):
            continue
        # 1 つのテストで複数の行を確かめるときは、コメントを続けて書ける
        start = index + 1
        while start < len(lines) and lines[start].lstrip().startswith("//"):
            start += 1
        body: str | None = None
        skipped = False
        if start < len(lines) and TEST_ATTRIBUTE.match(lines[start]):
            end = next((i for i in range(start, len(lines)) if lines[i].rstrip() == "    }"), len(lines) - 1)
            method = [item for item in lines[start:end + 1] if not item.lstrip().startswith("//")]
            # 業務ルールの文は [Theory] 全体で確かめることがあるため、[Theory] の前のコメントには、すべての InlineData を対応させる
            whole = match.group(1).startswith("OP-") and "[Theory" in method[0]
            body = "\n".join([method[0], *(item for item in method[1:] if whole or "[InlineData" not in item)])
            # Theory の属性は InlineData より上にある
            first = start
            while first > 0 and lines[first - 1].strip().startswith(("[", "//")):
                first -= 1
            skipped = any(SKIPPED.search(item) for item in lines[first:end] if TEST_ATTRIBUTE.match(item))
        row = tuple(cell.strip() for cell in match.group(2).split("|"))
        cases.append(TestCase(path, index + 1, match.group(1), row, body, skipped))
    return cases
