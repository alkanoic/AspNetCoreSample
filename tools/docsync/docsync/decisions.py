"""設計書の判定表(DT)の行と、テストケースの対応を照合する。

テストには、確かめる行をそのままコメントで書く。行を足したときだけでなく、条件や結果を変えたときも検出できる。
    // DT-WRK-002: 下書き | N | 不可 | WRK-E012
    [Fact]
"""

from __future__ import annotations

from dataclasses import dataclass
from pathlib import Path
import re

from .parser import DT_DEFINITION, ERROR_CODE, extract_tables

ROW_COMMENT = re.compile(r"^\s*//\s*(DT-[A-Z0-9]+-\d+):\s*(.*?)\s*$")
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
    tables: dict[str, list[Row]] = {}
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
        tables[match.group(1)] = [tuple(row.values()) for row in extracted[0][1]] if extracted else []
    return tables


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
