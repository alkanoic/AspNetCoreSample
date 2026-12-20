"""未確定事項(OPEN-xxx-nnn)の解析・検査・索引への展開。

各塊の設計書の `## 未確定事項` 表を正とする。
本文やコードからは ID(OPEN-xxx-nnn)で参照し、確定したら表の行ごと削除する。
"""

from __future__ import annotations

from dataclasses import dataclass
from pathlib import Path
import re

from .parser import AggregateDoc, OPERATION_ID, parse_markdown_table

OPEN_ID = re.compile(r"\bOPEN-[A-Z0-9]+-\d+\b")
OPEN_ID_FORMAT = re.compile(r"^OPEN-([A-Z0-9]+)-(\d{3})$")
OPERATION_RANGE = re.compile(r"(OP-[A-Z0-9]+-)(\d+)\s*[〜~～]\s*(\d+)")
HEADING = "## 未確定事項"
STATUS_OPEN = "未確定"
STATUS_RESOLVED = "解決済"
STATUSES = (STATUS_OPEN, STATUS_RESOLVED)
INDEX_BEGIN = "<!-- docsync:open-items:begin -->"
INDEX_END = "<!-- docsync:open-items:end -->"
REQUIRED_COLUMNS = ("ID", "内容", "影響する操作", "状態")


@dataclass(frozen=True)
class OpenItem:
    id: str
    content: str
    operations: str
    status: str


def section_range(lines: list[str]) -> tuple[int, int] | None:
    """`## 未確定事項` 節の [開始, 終了) 行番号。節がなければ None。"""
    start = next((i for i, line in enumerate(lines) if line.strip() == HEADING), None)
    if start is None:
        return None
    end = next(
        (i for i in range(start + 1, len(lines)) if lines[i].startswith("#")),
        len(lines),
    )
    return start, end


def parse_open_items(text: str) -> tuple[list[OpenItem], list[str]]:
    """未確定事項の表を読む。戻り値は (行, 書式エラーのメッセージ)。"""
    lines = text.splitlines()
    span = section_range(lines)
    if span is None:
        return [], []
    table_lines = [line for line in lines[span[0] + 1 : span[1]] if line.strip().startswith("|")]
    if not table_lines:
        return [], [f"{HEADING} に表がありません(表: {' | '.join(REQUIRED_COLUMNS)})"]
    headers, rows = parse_markdown_table(table_lines)
    missing = [column for column in REQUIRED_COLUMNS if column not in headers]
    if missing:
        return [], [f"{HEADING} の表に列がありません: {', '.join(missing)}"]
    items = [
        OpenItem(row["ID"], row["内容"], row["影響する操作"], row["状態"]) for row in rows
    ]
    return items, []


def expand_operations(value: str) -> list[str]:
    """`OP-WRK-001〜004` の範囲表記を展開し、OP-ID の一覧にする。"""
    result = OPERATION_ID.findall(OPERATION_RANGE.sub("", value))
    for prefix, first, last in OPERATION_RANGE.findall(value):
        width = len(first)
        result.extend(f"{prefix}{number:0{width}d}" for number in range(int(first), int(last) + 1))
    return result


def _body_without_table(aggregate: AggregateDoc) -> str:
    lines = aggregate.text.splitlines()
    span = section_range(lines)
    if span is None:
        return aggregate.text
    return "\n".join(lines[: span[0]] + lines[span[1] :])


def check_open_items(aggregates: list[AggregateDoc]) -> list["Issue"]:
    """参照元は各塊の本文のみ。画面設計書の展開結果は写しなので数えない。"""
    from .checks import Issue

    issues: list[Issue] = []
    seen: dict[str, Path] = {}
    all_operations = {op for aggregate in aggregates for op in aggregate.operations}
    all_defined = {item.id for aggregate in aggregates for item in parse_open_items(aggregate.text)[0]}
    for aggregate in aggregates:
        items, format_errors = parse_open_items(aggregate.text)
        issues.extend(Issue(aggregate.path, message) for message in format_errors)
        prefix = aggregate.id.split("-")[1] if aggregate.id.count("-") >= 2 else ""
        body = _body_without_table(aggregate)
        references = set(OPEN_ID.findall(body))
        defined = {item.id for item in items}

        for item in items:
            match = OPEN_ID_FORMAT.match(item.id)
            if not match:
                issues.append(Issue(aggregate.path, f"未確定事項の ID が OPEN-xxx-nnn 形式ではありません: {item.id}"))
            elif prefix and match.group(1) != prefix:
                issues.append(Issue(aggregate.path, f"未確定事項の ID の塊コードが {prefix} ではありません: {item.id}"))
            if item.id in seen:
                issues.append(Issue(aggregate.path, f"未確定事項の ID が重複しています: {item.id} ({seen[item.id].name})"))
            seen[item.id] = aggregate.path
            if item.status == STATUS_RESOLVED:
                issues.append(Issue(aggregate.path, f"解決済みの未確定事項は表から削除してください: {item.id}"))
            elif item.status != STATUS_OPEN:
                issues.append(Issue(aggregate.path, f"未確定事項の状態は {'/'.join(STATUSES)} のどちらかです: {item.id} = {item.status!r}"))
            if not item.content:
                issues.append(Issue(aggregate.path, f"未確定事項の内容が空です: {item.id}"))
            for operation_id in expand_operations(item.operations):
                if operation_id not in all_operations:
                    issues.append(Issue(aggregate.path, f"未確定事項 {item.id} の影響する操作が存在しません: {operation_id}"))
            if item.id not in references:
                issues.append(Issue(aggregate.path, f"未確定事項がどこからも参照されていません: {item.id} (本文で ID を参照してください)"))

        for reference in sorted(references):
            if reference not in all_defined:
                issues.append(Issue(aggregate.path, f"表にない未確定事項を参照しています: {reference}"))
    return issues


def render_index_block(aggregates: list[AggregateDoc], docs_root: Path) -> str:
    rows = ["| ID | 内容 | 影響する操作 | 設計書 |", "|---|---|---|---|"]
    count = 0
    for aggregate in aggregates:
        items, _ = parse_open_items(aggregate.text)
        relative = aggregate.path.relative_to(docs_root).as_posix()
        for item in items:
            if item.status == STATUS_OPEN:
                count += 1
                rows.append(
                    f"| {item.id} | {item.content} | {item.operations} | [{aggregate.id}]({relative}#未確定事項) |"
                )
    if count == 0:
        return "未確定事項はありません。"
    return "\n".join(rows)


def expand_index(index_text: str, aggregates: list[AggregateDoc], docs_root: Path) -> str | None:
    """索引の自動生成ブロックを最新化したテキストを返す。ブロックがなければ None。"""
    begin = index_text.find(INDEX_BEGIN)
    end = index_text.find(INDEX_END)
    if begin < 0 or end < begin:
        return None
    block = render_index_block(aggregates, docs_root)
    return f"{index_text[: begin + len(INDEX_BEGIN)]}\n{block}\n{index_text[end:]}"


def count_open(aggregates: list[AggregateDoc]) -> int:
    return sum(
        1
        for aggregate in aggregates
        for item in parse_open_items(aggregate.text)[0]
        if item.status == STATUS_OPEN
    )
