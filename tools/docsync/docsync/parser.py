"""Markdown 設計書パーサー。"""

from __future__ import annotations

from dataclasses import dataclass, field
from pathlib import Path
import re

# COM は、共通の決まりの組(ssot/*-common.md)
OPERATION_HEADING = re.compile(r"^###\s+((?:OP|COM)-[A-Z0-9]+-\d+)\s+(.+?)\s*$")
SECTION_HEADING = re.compile(r"^####\s+(.+?)\s*$")
MARKER_BEGIN = re.compile(r"<!--\s*ssot:begin\s+((?:OP|COM)-[A-Z0-9]+-\d+)#([^>]+?)\s*-->")
# tools/doclinks/related.py が末尾に生成する「関連文書」の始まり。操作の節の本文には含めない
RELATED_BEGIN = "<!-- related:begin"
MARKER_END = re.compile(r"^\s*<!--\s*ssot:end\s*-->\s*$")
ERROR_HEADERS = ["コード", "識別子", "メッセージ"]
TABLE_TOKEN = re.compile(r"\b[A-Z][A-Z0-9_]{2,}\b")
DT_DEFINITION = re.compile(r"^\*\*(DT-[A-Z0-9]+-\d+)\s+[^*]+\*\*\s*$")
ERROR_CODE = re.compile(r"\b([A-Z]{3})-E(\d{3})\b")
DT_ID = re.compile(r"\bDT-[A-Z0-9]+-\d+\b")
OPERATION_ID = re.compile(r"\bOP-[A-Z0-9]+-\d+\b")
SEPARATOR_CELL = re.compile(r"^:?-{2,}:?$")


class ParseError(Exception):
    """設計書の書式エラー。"""


@dataclass
class CompositionTable:
    table: str
    role: str
    multiplicity: str
    note: str

    @property
    def is_reference(self) -> bool:
        return "他塊参照" in self.role


@dataclass
class Operation:
    id: str
    name: str
    sections: dict[str, str] = field(default_factory=dict)


@dataclass(frozen=True)
class ErrorDefinition:
    code: str
    identifier: str
    message: str


@dataclass
class AggregateDoc:
    path: Path
    text: str
    meta: dict[str, str]
    tables: list[CompositionTable]
    operations: dict[str, Operation]
    # エラーコードの一覧(ssot/errors.md)のうち、この塊の節に書かれたもの
    errors: list[ErrorDefinition] = field(default_factory=list)
    # 更新に共通の決まり(ssot/updates-common.md)
    common: AggregateDoc | None = None
    # front matter の applies にこの塊を書いた、いくつかの塊に共通の決まり(ssot/work-common.md など)
    shared: list[AggregateDoc] = field(default_factory=list)

    @property
    def applies(self) -> list[str]:
        return [item.strip() for item in self.meta.get("applies", "").strip("[]").split(",") if item.strip()]

    @property
    def id(self) -> str:
        return self.meta.get("id", self.path.stem)

    @property
    def owned_tables(self) -> set[str]:
        return {t.table for t in self.tables if not t.is_reference}

    @property
    def composition_tables(self) -> set[str]:
        return {t.table for t in self.tables}


@dataclass
class Marker:
    start_line: int
    end_line: int
    operation_id: str
    section: str
    body: str


@dataclass
class ScreenDoc:
    path: Path
    text: str
    meta: dict[str, str]
    operations: list[str]
    markers: list[Marker]
    common: AggregateDoc | None = None


def parse_frontmatter(lines: list[str]) -> tuple[dict[str, str], int]:
    """先頭の YAML 風 frontmatter を読み、本文の開始行を返す。"""
    if not lines or lines[0].strip() != "---":
        return {}, 0
    meta: dict[str, str] = {}
    for index, line in enumerate(lines[1:], start=1):
        if line.strip() == "---":
            return meta, index + 1
        if ":" not in line:
            continue
        key, value = line.split(":", 1)
        meta[key.strip()] = value.strip()
    raise ParseError("frontmatter が閉じられていません")


def parse_markdown_table(lines: list[str]) -> tuple[list[str], list[dict[str, str]]]:
    """Markdown テーブルの行リストをヘッダーと行辞書に変換する。"""
    rows: list[list[str]] = []
    for line in lines:
        cells = [cell.strip() for cell in line.strip().strip("|").split("|")]
        rows.append(cells)
    if not rows:
        return [], []
    headers = rows[0]
    data: list[dict[str, str]] = []
    for cells in rows[1:]:
        if all(SEPARATOR_CELL.match(cell) for cell in cells if cell):
            continue
        padded = cells + [""] * (len(headers) - len(cells))
        data.append(dict(zip(headers, padded)))
    return headers, data


def extract_tables(text: str) -> list[tuple[list[str], list[dict[str, str]]]]:
    """本文中の Markdown テーブルをすべて抽出する。"""
    tables: list[tuple[list[str], list[dict[str, str]]]] = []
    block: list[str] = []
    for line in text.splitlines():
        if line.strip().startswith("|"):
            block.append(line)
        elif block:
            tables.append(parse_markdown_table(block))
            block = []
    if block:
        tables.append(parse_markdown_table(block))
    return tables


def primary_table_name(cell: str) -> str | None:
    """テーブル列から主テーブル名を取り出す。`WORK_SCHEDULE / DETAIL` は先頭を返す。"""
    match = TABLE_TOKEN.search(cell)
    return match.group(0) if match else None


def _parse_composition(lines: list[str]) -> list[CompositionTable]:
    in_section = False
    block: list[str] = []
    tables: list[CompositionTable] = []
    for line in lines:
        if line.startswith("## "):
            if in_section and block:
                break
            in_section = line.strip() == "## 構成一覧"
            continue
        if not in_section:
            continue
        if line.strip().startswith("|"):
            block.append(line)
        elif block:
            break
    if not block:
        return []
    headers, rows = parse_markdown_table(block)
    for row in rows:
        table = primary_table_name(row.get("テーブル", ""))
        if table is None:
            continue
        tables.append(
            CompositionTable(
                table=table,
                role=row.get("役割", ""),
                multiplicity=row.get("多重度", ""),
                note=row.get("備考", ""),
            )
        )
    return tables


def parse_aggregate(path: Path) -> AggregateDoc:
    text = path.read_text(encoding="utf-8")
    lines = text.splitlines()
    meta, body_start = parse_frontmatter(lines)
    body_lines = lines[body_start:]
    tables = _parse_composition(body_lines)
    operations: dict[str, Operation] = {}
    current_op: Operation | None = None
    current_section: str | None = None
    buffer: list[str] = []

    def flush_section() -> None:
        nonlocal buffer, current_section
        if current_op is not None and current_section is not None:
            body = "\n".join(buffer).strip("\n")
            current_op.sections[current_section] = body
        buffer = []
        current_section = None

    for line in body_lines:
        if line.startswith("### "):
            flush_section()
            match = OPERATION_HEADING.match(line)
            if match:
                current_op = Operation(id=match.group(1), name=match.group(2))
                operations[current_op.id] = current_op
            else:
                current_op = None
            continue
        if line.startswith("#### "):
            flush_section()
            match = SECTION_HEADING.match(line)
            if current_op is not None and match:
                current_section = match.group(1).strip()
            continue
        if line.startswith(("## ", "# ", RELATED_BEGIN)):
            flush_section()
            current_op = None
            continue
        # 塊の節に展開したマーカーの行は除く。その節を画面に展開したときに、マーカーが入れ子にならないようにする
        if MARKER_BEGIN.search(line) or MARKER_END.match(line):
            continue
        if current_op is not None and current_section is not None:
            buffer.append(line)
    flush_section()
    return AggregateDoc(path=path, text=text, meta=meta, tables=tables, operations=operations)


def parse_markers(path: Path, lines: list[str]) -> list[Marker]:
    markers: list[Marker] = []
    index = 0
    while index < len(lines):
        match = MARKER_BEGIN.search(lines[index])
        if not match:
            index += 1
            continue
        start = index
        operation_id = match.group(1)
        section = match.group(2).strip()
        index += 1
        while index < len(lines) and not MARKER_END.match(lines[index]):
            index += 1
        if index >= len(lines):
            raise ParseError(
                f"{path}:{start + 1} の ssot:begin({operation_id}#{section}) に対応する ssot:end がありません"
            )
        body = "\n".join(lines[start + 1 : index]).strip("\n")
        markers.append(
            Marker(
                start_line=start,
                end_line=index,
                operation_id=operation_id,
                section=section,
                body=body,
            )
        )
        index += 1
    return markers


def parse_screen(path: Path) -> ScreenDoc:
    text = path.read_text(encoding="utf-8")
    lines = text.splitlines()
    meta, _ = parse_frontmatter(lines)
    operations = [
        op.strip()
        for op in meta.get("operations", "").strip().strip("[]").split(",")
        if op.strip()
    ]
    markers = parse_markers(path, lines)
    return ScreenDoc(path=path, text=text, meta=meta, operations=operations, markers=markers)


def parse_error_definitions(text: str) -> list[ErrorDefinition]:
    """「コード | 識別子 | メッセージ」の表をすべて集め、文書の出現順に返す。"""
    return [
        ErrorDefinition(row["コード"], row["識別子"], row["メッセージ"])
        for headers, rows in extract_tables(text)
        if headers == ERROR_HEADERS
        for row in rows
    ]


def error_list_path(docs_root: Path) -> Path:
    return docs_root / "ssot" / "errors.md"


def parse_error_list(text: str) -> dict[str, list[ErrorDefinition]]:
    """エラーコードの一覧を、塊の ID → 定義で返す。塊の節の外に書かれた定義は、空の ID に入れる。"""
    parts = re.split(r"^## (.+?)[ \t]*$", text, flags=re.MULTILINE)
    result = {"": parse_error_definitions(parts[0])}
    for title, body in zip(parts[1::2], parts[2::2]):
        match = re.match(r"AGG-[A-Z0-9]+-\d+\b", title)
        result.setdefault(match.group(0) if match else "", []).extend(parse_error_definitions(body))
    return result


def load_shared(docs_root: Path) -> list[AggregateDoc]:
    """いくつかの塊に共通の決まりの文書(front matter に applies があるもの)を返す。"""
    docs = [parse_aggregate(path) for path in sorted((docs_root / "ssot").glob("*-common.md"))]
    return [doc for doc in docs if "applies" in doc.meta]


def load_docs(docs_root: Path) -> tuple[list[AggregateDoc], list[ScreenDoc]]:
    aggregates_dir = docs_root / "ssot" / "aggregates"
    screens_dir = docs_root / "screens"
    aggregates = [
        parse_aggregate(path)
        for path in sorted(aggregates_dir.glob("*.md"))
    ]
    screens = [
        parse_screen(path)
        for path in sorted(screens_dir.glob("*.md"))
    ]
    errors_path = error_list_path(docs_root)
    if errors_path.is_file():
        errors = parse_error_list(errors_path.read_text(encoding="utf-8"))
        for aggregate in aggregates:
            aggregate.errors = errors.get(aggregate.id, [])
    updates_path = docs_root / "ssot" / "updates-common.md"
    if updates_path.is_file():
        updates = parse_aggregate(updates_path)
        for aggregate in aggregates:
            aggregate.common = updates
    for shared in load_shared(docs_root):
        for aggregate in aggregates:
            if aggregate.id in shared.applies:
                aggregate.shared.append(shared)
    common_path = docs_root / "ssot" / "screens-common.md"
    if common_path.is_file():
        common = parse_aggregate(common_path)
        for screen in screens:
            screen.common = common
    return aggregates, screens


def get_section(
    aggregates: list[AggregateDoc], operation_id: str, section: str
) -> str | None:
    """全 AGG を横断して操作の節本文を返す。"""
    for aggregate in aggregates:
        operation = aggregate.operations.get(operation_id)
        if operation is not None:
            return operation.sections.get(section)
    return None
