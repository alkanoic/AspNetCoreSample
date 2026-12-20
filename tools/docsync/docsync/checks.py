"""DocSync の展開・整合性検査。"""

from __future__ import annotations

from dataclasses import dataclass
from pathlib import Path
import re

from .openitems import OPEN_ID, check_open_items, parse_open_items
from .parser import (
    AggregateDoc,
    ERROR_CODE,
    DT_DEFINITION,
    DT_ID,
    OPERATION_ID,
    ScreenDoc,
    extract_tables,
    get_section,
    primary_table_name,
)

WRITE_ACTIONS = ("INSERT", "UPDATE", "DELETE")
ENTITY_BLOCK = re.compile(r"^\[Entity\]\s*$", re.MULTILINE)
ER_TABLE = re.compile(r"^PName=(.+)$", re.MULTILINE)
MERMAID_STATE_BLOCK = re.compile(r"```mermaid\s*\n\s*stateDiagram(?:-v2)?\s*\n(.*?)```", re.DOTALL)
MERMAID_TRANSITION = re.compile(r"^\s*(\S+)\s*-->\s*(\S+?)\s*(?::.*)?$")
# 状態定数: 直前の <summary> に状態名(設計書の状態遷移図と同じ名前)を書く
STATUS_CONSTANT = re.compile(
    r"///\s*<summary>\s*([^<]+?)\s*</summary>\s*\n\s*public\s+const\s+string\s+\w+\s*="
)


@dataclass(frozen=True)
class Issue:
    path: Path
    message: str

    def __str__(self) -> str:
        return f"{self.path}: {self.message}"


def canonical_section(aggregates: list[AggregateDoc], operation_id: str, section: str) -> str | None:
    content = get_section(aggregates, operation_id, section)
    if content is None:
        return None
    return content.strip("\n")


def expand_screen(
    screen: ScreenDoc, aggregates: list[AggregateDoc]
) -> tuple[str, list[Issue]]:
    """screen の ssot マーカーを AGG の節本文で展開したテキストを返す。"""
    lines = screen.text.splitlines()
    issues: list[Issue] = []
    output: list[str] = []
    cursor = 0
    for marker in screen.markers:
        content = canonical_section(aggregates, marker.operation_id, marker.section)
        if content is None:
            issues.append(
                Issue(
                    screen.path,
                    f"参照先が見つかりません: {marker.operation_id}#{marker.section}",
                )
            )
            content = ""
        output.extend(lines[cursor : marker.start_line + 1])
        if content:
            output.extend(content.splitlines())
        output.append(lines[marker.end_line])
        cursor = marker.end_line + 1
    output.extend(lines[cursor:])
    text = "\n".join(output)
    if screen.text.endswith("\n"):
        text += "\n"
    return text, issues


def _check_aggregate_ids(aggregates: list[AggregateDoc]) -> list[Issue]:
    issues: list[Issue] = []
    seen_ops: dict[str, Path] = {}
    dt_definitions: dict[str, Path] = {}
    for aggregate in aggregates:
        for field in ("id", "name", "root", "code"):
            if not aggregate.meta.get(field):
                issues.append(Issue(aggregate.path, f"frontmatter に {field} がありません"))
        if not aggregate.path.stem.startswith(aggregate.id):
            issues.append(
                Issue(aggregate.path, f"ファイル名が AGG ID({aggregate.id}) で始まっていません")
            )
        for operation in aggregate.operations.values():
            if operation.id in seen_ops:
                issues.append(
                    Issue(
                        aggregate.path,
                        f"操作 ID が重複しています: {operation.id} (初出: {seen_ops[operation.id]})",
                    )
                )
            else:
                seen_ops[operation.id] = aggregate.path
            if not operation.sections:
                issues.append(Issue(aggregate.path, f"{operation.id} に節がありません"))
        defined = set()
        for line in aggregate.text.splitlines():
            match = DT_DEFINITION.match(line)
            if match:
                defined.add(match.group(1))
        for dt_id in sorted(defined):
            if dt_id in dt_definitions:
                issues.append(
                    Issue(
                        aggregate.path,
                        f"DT ID の定義が重複しています: {dt_id} (初出: {dt_definitions[dt_id]})",
                    )
                )
            else:
                dt_definitions[dt_id] = aggregate.path
    for aggregate in aggregates:
        for dt_id in sorted(set(DT_ID.findall(aggregate.text))):
            if dt_id not in dt_definitions:
                issues.append(Issue(aggregate.path, f"未定義の DT ID を参照しています: {dt_id}"))
    return issues


def _check_tables(
    aggregates: list[AggregateDoc],
    er_tables: set[str] | None = None,
    er_path: Path | None = None,
) -> list[Issue]:
    issues: list[Issue] = []
    owned_by: dict[str, Path] = {}
    known_tables: set[str] = set()
    for aggregate in aggregates:
        for table in aggregate.tables:
            known_tables.add(table.table)
            if table.is_reference:
                continue
            if table.table in owned_by:
                issues.append(
                    Issue(
                        aggregate.path,
                        f"テーブルの所有が重複しています: {table.table} (初出: {owned_by[table.table]})",
                    )
                )
            else:
                owned_by[table.table] = aggregate.path
    for aggregate in aggregates:
        owned = aggregate.owned_tables
        for operation in aggregate.operations.values():
            update_spec = operation.sections.get("データ更新仕様")
            if update_spec is not None:
                for _, rows in extract_tables(update_spec):
                    for row in rows:
                        table = primary_table_name(row.get("テーブル", ""))
                        if table is None:
                            issues.append(
                                Issue(aggregate.path, f"{operation.id} のテーブル名を解釈できません")
                            )
                            continue
                        action = row.get("操作", "").upper()
                        if any(word in action for word in WRITE_ACTIONS):
                            if table not in owned:
                                issues.append(
                                    Issue(
                                        aggregate.path,
                                        f"{operation.id} が更新する {table} が構成一覧(所有)にありません",
                                    )
                                )
                        elif table not in known_tables:
                            issues.append(
                                Issue(
                                    aggregate.path,
                                    f"{operation.id} が参照する {table} がどの塊の構成一覧にもありません",
                                )
                            )
            acquired = operation.sections.get("取得内容")
            if acquired is not None:
                for _, rows in extract_tables(acquired):
                    for row in rows:
                        table = primary_table_name(row.get("テーブル", ""))
                        if table is None:
                            continue
                        if table not in known_tables:
                            issues.append(
                                Issue(
                                    aggregate.path,
                                    f"{operation.id} が取得する {table} がどの塊の構成一覧にもありません",
                                )
                            )
    if er_tables is not None:
        normalized_er = {name.lower() for name in er_tables}
        for table in sorted(known_tables):
            if table.lower() not in normalized_er:
                issues.append(
                    Issue(er_path or Path("ER"), f"ER に存在しないテーブルです: {table}")
                )
    return issues


def _check_screens(
    aggregates: list[AggregateDoc], screens: list[ScreenDoc]
) -> list[Issue]:
    issues: list[Issue] = []
    operations = {
        op_id: (aggregate, operation)
        for aggregate in aggregates
        for op_id, operation in aggregate.operations.items()
    }
    for screen in screens:
        if not screen.meta.get("id"):
            issues.append(Issue(screen.path, "frontmatter に id がありません"))
        for op_id in screen.operations:
            if op_id not in operations:
                issues.append(
                    Issue(screen.path, f"operations に未定義の操作 ID があります: {op_id}")
                )
        for marker in screen.markers:
            ref = f"{marker.operation_id}#{marker.section}"
            target = operations.get(marker.operation_id)
            if target is None:
                issues.append(Issue(screen.path, f"ssot マーカーの操作が未定義です: {ref}"))
                continue
            if marker.section not in target[1].sections:
                issues.append(Issue(screen.path, f"ssot マーカーの節が未定義です: {ref}"))
                continue
            if marker.operation_id not in screen.operations:
                issues.append(
                    Issue(
                        screen.path,
                        f"ssot マーカーの操作が frontmatter operations にありません: {marker.operation_id}",
                    )
                )
            expected = (target[1].sections.get(marker.section) or "").strip("\n")
            if marker.body.strip("\n") != expected:
                issues.append(
                    Issue(
                        screen.path,
                        f"ssot マーカー展開が最新ではありません: {ref} (docsync expand を実行してください)",
                    )
                )
    return issues


def parse_doc_states(text: str) -> set[str]:
    """状態遷移図(mermaid stateDiagram)の状態名を抽出する。[*] は除く。"""
    states: set[str] = set()
    for block in MERMAID_STATE_BLOCK.findall(text):
        for line in block.splitlines():
            match = MERMAID_TRANSITION.match(line)
            if match:
                states.update(name for name in match.groups() if name != "[*]")
    return states


def parse_code_states(code_dir: Path) -> tuple[set[str], list[Path]]:
    """コードフォルダ内の *Status.cs から状態名(定数の summary)を抽出する。"""
    files = sorted(code_dir.rglob("*Status.cs"))
    states: set[str] = set()
    for path in files:
        states.update(STATUS_CONSTANT.findall(path.read_text(encoding="utf-8", errors="ignore")))
    return states, files


def _check_states(aggregate: AggregateDoc, code_dir: Path) -> list[Issue]:
    doc_states = parse_doc_states(aggregate.text)
    if not doc_states:
        return []
    code_states, files = parse_code_states(code_dir)
    if not files:
        return [Issue(aggregate.path, f"状態定義(*Status.cs)がコードにありません: {code_dir}")]
    issues = [
        Issue(aggregate.path, f"設計書の状態がコードにありません: {state}")
        for state in sorted(doc_states - code_states)
    ]
    issues.extend(
        Issue(aggregate.path, f"コードの状態が設計書の状態遷移図にありません: {state}")
        for state in sorted(code_states - doc_states)
    )
    return issues


def _check_code_root(
    aggregates: list[AggregateDoc], code_root: Path
) -> list[Issue]:
    issues: list[Issue] = []
    for aggregate in aggregates:
        code = aggregate.meta.get("code")
        if not code or aggregate.meta.get("code-status") == "planned":
            continue  # code-status: planned は未実装の塊。コードの検査を省く
        code_dir = code_root / code
        if not code_dir.is_dir():
            issues.append(Issue(aggregate.path, f"コードフォルダがありません: {code_dir}"))
            continue
        doc_codes = set(ERROR_CODE.findall(aggregate.text))
        doc_code_tokens = {f"{prefix}-E{number}" for prefix, number in doc_codes}
        cs_text = "\n".join(
            path.read_text(encoding="utf-8", errors="ignore")
            for path in sorted(code_dir.rglob("*.cs"))
        )
        code_tokens = {
            f"{prefix}-E{number}" for prefix, number in ERROR_CODE.findall(cs_text)
        }
        for token in sorted(doc_code_tokens - code_tokens):
            issues.append(
                Issue(aggregate.path, f"設計書のエラーコードがコードにありません: {token}")
            )
        for token in sorted(code_tokens - doc_code_tokens):
            issues.append(
                Issue(aggregate.path, f"コードのエラーコードが設計書にありません: {token}")
            )
        issues.extend(_check_states(aggregate, code_dir))
        defined_open = {item.id for item in parse_open_items(aggregate.text)[0]}
        for open_id in sorted(set(OPEN_ID.findall(cs_text)) - defined_open):
            issues.append(Issue(aggregate.path, f"コードが表にない未確定事項を参照しています: {open_id}"))
        for operation_id in aggregate.operations:
            if not (code_dir / operation_id).is_dir():
                issues.append(
                    Issue(aggregate.path, f"操作フォルダがありません: {code_dir / operation_id}")
                )
    return issues


def parse_er_tables(er_path: Path) -> set[str]:
    """A5:ER の [Entity] ブロックから PName を抽出する。"""
    text = er_path.read_text(encoding="utf-8")
    tables: set[str] = set()
    for block in ENTITY_BLOCK.split(text)[1:]:
        match = ER_TABLE.search(block)
        if match:
            tables.add(match.group(1).strip())
    return tables


def check_er(aggregates: list[AggregateDoc], er_path: Path) -> list[Issue]:
    return _check_tables(aggregates, er_tables=parse_er_tables(er_path), er_path=er_path)


def check_code_root(aggregates: list[AggregateDoc], code_root: Path) -> list[Issue]:
    return _check_code_root(aggregates, code_root)


def check_docs(aggregates: list[AggregateDoc], screens: list[ScreenDoc]) -> list[Issue]:
    issues: list[Issue] = []
    issues.extend(_check_aggregate_ids(aggregates))
    issues.extend(_check_tables(aggregates))
    issues.extend(_check_screens(aggregates, screens))
    issues.extend(check_open_items(aggregates))
    return issues
