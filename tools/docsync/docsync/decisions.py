"""設計書の判定表(DT)の行・不変条件(INV)と、テストケースの対応を照合する。

テストには、確かめる行をそのままコメントで書く。行を足したときだけでなく、条件や結果を変えたときも検出できる。
    // DT-WRK-002: 下書き | N | 不可 | WRK-E012
    [Fact]
不変条件も同じ書き方で、設計書の文をそのまま書く。
    // INV-WRK-001: 実績が参照する予定は、確定している
"""

from __future__ import annotations

from dataclasses import dataclass
from pathlib import Path
import re

from .parser import DT_DEFINITION, ERROR_CODE, extract_tables

ROW_COMMENT = re.compile(r"^\s*//\s*((?:DT|INV)-[A-Z0-9]+-\d+):\s*(.*?)\s*$")
INVARIANT_HEADING = "## 不変条件"
INVARIANT = re.compile(r"^- (INV-[A-Z0-9]+-\d+): (\S.*?)\s*$")
INVARIANT_ID = re.compile(r"\bINV-[A-Z0-9]+-\d+\b")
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


def parse_decision_tables_with_headers(text: str) -> dict[str, tuple[list[str], list[Row]]]:
    tables: dict[str, tuple[list[str], list[Row]]] = {}
    lines = text.splitlines()
    for index, line in enumerate(lines):
        if not (match := DT_DEFINITION.match(line)):
            continue
        block: list[str] = []
        for following in lines[index + 1:]:
            if following.startswith("|"):
                block.append(following)
            elif block or following.strip():
                break
        extracted = extract_tables("\n".join(block))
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


def invariant_row(sentence: str) -> Row:
    """テストのコメントと比べられるように、判定表の行と同じ形にする。"""
    return tuple(cell.strip() for cell in sentence.split("|"))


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
            body = "\n".join([method[0], *(item for item in method[1:] if "[InlineData" not in item)])
            # Theory の属性は InlineData より上にある
            first = start
            while first > 0 and lines[first - 1].strip().startswith(("[", "//")):
                first -= 1
            skipped = any(SKIPPED.search(item) for item in lines[first:end] if TEST_ATTRIBUTE.match(item))
        row = tuple(cell.strip() for cell in match.group(2).split("|"))
        cases.append(TestCase(path, index + 1, match.group(1), row, body, skipped))
    return cases
