"""DocSync の展開・整合性検査。"""

from __future__ import annotations

from dataclasses import dataclass
import os
from pathlib import Path
import re

from .definitions import (
    POLICY_TOKEN,
    parse_policy_definitions,
    parse_state_definitions,
    parse_value_sets,
    referenced_error_codes,
    valid_identifier,
)
from .openitems import OPEN_ID, check_open_items, parse_open_items
from .coverage import check_decision_coverage
from .decisions import (
    INVARIANT_ID,
    error_codes,
    format_row,
    invariant_row,
    missing_example_values,
    parse_decision_tables,
    parse_examples,
    parse_invariants,
    parse_rules,
    parse_test_cases,
)
from .independence import AGGREGATE_ALLOWED_SECTIONS, SCREEN_ALLOWED_SECTIONS, find_method_terms
from .parser import (
    AggregateDoc,
    ERROR_CODE,
    error_list_path,
    parse_error_definitions,
    parse_error_list,
    DT_DEFINITION,
    DT_ID,
    Marker,
    OPERATION_ID,
    Operation,
    ScreenDoc,
    extract_tables,
    get_section,
    load_shared,
    parse_markers,
    primary_table_name,
)

WRITE_ACTIONS = ("INSERT", "UPDATE", "DELETE")
ENTITY_BLOCK = re.compile(r"^\[Entity\]\s*$", re.MULTILINE)
ER_TABLE = re.compile(r"^PName=(.+)$", re.MULTILINE)
MERMAID_STATE_BLOCK = re.compile(r"```mermaid\s*\n\s*stateDiagram(?:-v2)?\s*\n(.*?)```", re.DOTALL)
STATE_ASSIGNMENT = re.compile(r"状態=([^、,|\s]+)")
MERMAID_TRANSITION = re.compile(r"^\s*(\S+)\s*-->\s*(\S+?)\s*(?::.*)?$")
# 状態定数: 直前の <summary> に状態名(設計書の状態遷移図と同じ名前)を書く
STATUS_CONSTANT = re.compile(
    r"///\s*<summary>\s*([^<]+?)\s*</summary>\s*\n\s*public\s+const\s+string\s+\w+\s*="
)


# エラーコード定数と直後のメッセージ定数(WorkScheduleErrors.cs の書式)。 X = "WRK-E001"; XMessage = "...";
CODE_MESSAGE_CONSTANTS = re.compile(
    r'const\s+string\s+\w+\s*=\s*"([A-Z]{3}-E\d{3})"\s*;\s*'
    r'(?:///[^\n]*\n\s*)*public\s+const\s+string\s+\w+\s*=\s*"([^"]*)"\s*;'
)


# 画面の実装に書く画面 ID(コメントなど)
SCREEN_ID = re.compile(r"\bSCR-[A-Z0-9]+-\d+\b")
# 画面に共通の振る舞い(ssot/screens-common.md)
COMMON_SECTION = "振る舞い"
# 更新に共通の決まり(ssot/updates-common.md)。ルートのテーブルへの操作 → 当てはまる組
COMMON_UPDATE_GROUPS = {"INSERT": "COM-UPD-001", "UPDATE": "COM-UPD-002"}
COMMON_UPDATE_SECTION = re.compile(r"^## 更新に共通の決まり[ \t]*$(.*?)(?=^## |\Z)", re.MULTILINE | re.DOTALL)
COMMON_UPDATE_WORD = re.compile(r"ROW_VERSION|更新者|更新日時|作成者|作成日時|楽観排他|自分が開いた後に")
COMMON_ITEM = re.compile(r"^- (COM-[A-Z0-9]+-\d+-\d+): (\S.*)$")
SCREEN_SOURCE_SUFFIXES = {".vue", ".ts", ".cs", ".cshtml", ".razor"}
SCREEN_SOURCE_EXCLUDED_DIRS = {"node_modules", ".nuxt", ".output", ".data", "bin", "obj", "dist"}

# Minimal API の登録文。 group.MapPost("/", Register)....;
ENDPOINT_MAPPING = re.compile(r'\.Map(?:Get|Post|Put|Delete|Patch)\(\s*"[^"]*"\s*,\s*(\w+)\s*\)([^;]*);')
ENDPOINT_GROUP = re.compile(r"\.MapGroup\([^;]*;")
REQUIRED_POLICY = re.compile(r"\.RequireAuthorization\(\s*([^()\s][^()]*?)\s*\)")
# <summary> に操作 ID を書いたハンドラー(static メソッド)
OPERATION_HANDLER = re.compile(
    r"///\s*<summary>\s*(OP-[A-Z0-9]+-\d+)\b[^\n]*\n(?:\s*///[^\n]*\n)*"
    r"\s*(?:internal|public|private)\s+static\s+[^(;{]*?(\w+)\s*\("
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
    return _expand_markers(screen.path, screen.text, screen.markers, [*aggregates, *([screen.common] if screen.common else [])])


def expand_aggregate(aggregate: AggregateDoc) -> tuple[str, list[Issue]]:
    """塊の設計書の ssot マーカーを、共通の決まりで展開したテキストを返す。"""
    markers = parse_markers(aggregate.path, aggregate.text.splitlines())
    return _expand_markers(aggregate.path, aggregate.text, markers, [*([aggregate.common] if aggregate.common else []), *aggregate.shared])


def _expand_markers(path: Path, text: str, markers: list[Marker], sources: list[AggregateDoc]) -> tuple[str, list[Issue]]:
    lines = text.splitlines()
    issues: list[Issue] = []
    output: list[str] = []
    cursor = 0
    for marker in markers:
        content = canonical_section(sources, marker.operation_id, marker.section)
        if content is None:
            issues.append(Issue(path, f"参照先が見つかりません: {marker.operation_id}#{marker.section}"))
            content = ""
        output.extend(lines[cursor : marker.start_line + 1])
        if content:
            output.extend(content.splitlines())
        output.append(lines[marker.end_line])
        cursor = marker.end_line + 1
    output.extend(lines[cursor:])
    return "\n".join(output) + ("\n" if text.endswith("\n") else ""), issues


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
    if screens and screens[0].common:
        operations.update({key: (screens[0].common, group) for key, group in screens[0].common.operations.items()})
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
            if marker.operation_id.startswith("OP-") and marker.operation_id not in screen.operations:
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


def parse_doc_transitions(text: str) -> list[tuple[str, str, str]]:
    """状態遷移図の遷移を (遷移元, 遷移先, ラベル) で返す。"""
    return [
        (match.group(1), match.group(2), line.partition(":")[2].strip())
        for block in MERMAID_STATE_BLOCK.findall(text)
        for line in block.splitlines()
        if (match := MERMAID_TRANSITION.match(line))
    ]


def _check_transitions(aggregate: AggregateDoc) -> list[Issue]:
    """状態遷移図と、操作の節(操作名・データ更新仕様)の一致を検査する。図のとおりに動くかは xunit で検査する。"""
    transitions = parse_doc_transitions(aggregate.text)
    if not transitions:
        return []
    issues: list[Issue] = []
    seen: set[tuple[str, str]] = set()
    in_diagram: dict[str, set[str]] = {}
    for source, target, label in transitions:
        operation_id = label.split(" ")[0]
        operation = aggregate.operations.get(operation_id)
        if operation is None or label != f"{operation.id} {operation.name}":
            issues.append(Issue(aggregate.path, f"状態遷移図の操作が操作の見出しと一致しません: {source} --> {target}: {label}"))
            continue
        if (source, operation_id) in seen:
            issues.append(Issue(aggregate.path, f"同じ状態と操作の遷移が重複しています: {source}, {operation_id}"))
        seen.add((source, operation_id))
        in_diagram.setdefault(operation_id, set()).add(target)
    for operation in aggregate.operations.values():
        update_spec = operation.sections.get("データ更新仕様")
        if update_spec is None:
            continue
        if operation.id not in in_diagram:
            issues.append(Issue(aggregate.path, f"データを更新する操作が状態遷移図にありません: {operation.id}"))
            continue
        for state in STATE_ASSIGNMENT.findall(update_spec):
            if in_diagram[operation.id] != {state}:
                targets = "、".join(sorted(in_diagram[operation.id]))
                issues.append(Issue(aggregate.path, f"{operation.id} の遷移先が状態遷移図({targets})とデータ更新仕様({state})で異なります"))
    return issues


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


def parse_doc_messages(aggregate: AggregateDoc) -> dict[str, str]:
    """エラーコードの一覧から、エラーコード→メッセージを抽出する。"""
    return {e.code: e.message for e in aggregate.errors}


def parse_code_messages(cs_text: str) -> dict[str, str]:
    """コードのエラーコード定数と、直後のメッセージ定数の組を抽出する。"""
    return dict(CODE_MESSAGE_CONSTANTS.findall(cs_text))


def _check_messages(aggregate: AggregateDoc, cs_text: str) -> list[Issue]:
    """設計書とコードの両方にあるエラーコードについて、メッセージ文言の一致を検査する。"""
    doc_messages = parse_doc_messages(aggregate)
    code_messages = parse_code_messages(cs_text)
    return [
        Issue(
            aggregate.path,
            f"エラーメッセージが設計書とコードで異なります: {code} 設計書「{doc_messages[code]}」 コード「{code_messages[code]}」",
        )
        for code in sorted(doc_messages.keys() & code_messages.keys())
        if doc_messages[code] != code_messages[code]
    ]


def _check_endpoints(aggregate: AggregateDoc, code_dir: Path) -> list[Issue]:
    """操作 ID が、コード直下の *Endpoints.cs(Minimal API)のハンドラーに書かれていることを検査する。"""
    files = sorted(code_dir.glob("*Endpoints.cs"))
    if not files:
        return [Issue(aggregate.path, f"エンドポイント定義(*Endpoints.cs)がコードにありません: {code_dir}")]
    endpoint_text = "\n".join(path.read_text(encoding="utf-8", errors="ignore") for path in files)
    code_operations = set(OPERATION_ID.findall(endpoint_text))
    issues = [
        Issue(aggregate.path, f"操作 {operation_id} のエンドポイントがコードにありません: {code_dir}")
        for operation_id in sorted(set(aggregate.operations) - code_operations)
    ]
    issues.extend(
        Issue(aggregate.path, f"コードのエンドポイントが設計書にない操作を参照しています: {operation_id}")
        for operation_id in sorted(code_operations - set(aggregate.operations))
    )
    return issues


def _check_endpoint_policies(aggregate: AggregateDoc, code_dir: Path) -> list[Issue]:
    """設計書の権限の表と、エンドポイントの RequireAuthorization(ポリシー) の一致を検査する。

    ポリシーは生成した定数(`<prefix>Policies.<識別子>`)で指定させる。表にない操作がポリシーを要求するのもずれとする。
    「全従業員を対象にできる操作」のポリシーは、呼び出しの可否ではなく対象の範囲を決めるため、ハンドラーの中で使うことを検査する。
    """
    text = "\n".join(
        path.read_text(encoding="utf-8", errors="ignore") for path in sorted(code_dir.glob("*Endpoints.cs"))
    )
    group_policies = {p for group in ENDPOINT_GROUP.findall(text) for p in REQUIRED_POLICY.findall(group)}
    mapped = {handler: set(REQUIRED_POLICY.findall(rest)) for handler, rest in ENDPOINT_MAPPING.findall(text)}
    matches = list(OPERATION_HANDLER.finditer(text))
    handlers = {match.group(1): match.group(2) for match in matches}
    # ハンドラーの本体。次の操作の <summary> までを範囲とする
    bodies = {
        match.group(1): text[match.end() : following.start() if following else len(text)]
        for match, following in zip(matches, [*matches[1:], None])
    }
    expected: dict[str, set[str]] = {}
    scope_issues: list[Issue] = []
    for policy in parse_policy_definitions(aggregate.text):
        if policy.all_employees:
            constant = f"{aggregate.meta.get('prefix')}Policies.{policy.identifier}"
            used = {i for i, body in bodies.items() if re.search(rf"\b{re.escape(constant)}\b", body)}
            for operation_id in sorted((used ^ set(policy.operations)) & aggregate.operations.keys()):
                where = ("設計書", "コード") if operation_id in used else ("コード", "設計書")
                scope_issues.append(
                    Issue(
                        aggregate.path,
                        f"操作 {operation_id} の対象の範囲を決めるポリシー {constant} が、{where[1]}にあり、{where[0]}にありません",
                    )
                )
            continue
        for operation_id in policy.operations:
            expected.setdefault(operation_id, set()).add(f"{aggregate.meta.get('prefix')}Policies.{policy.identifier}")
    issues = scope_issues
    for operation_id in sorted(aggregate.operations):
        handler = handlers.get(operation_id)
        if handler not in mapped:
            # 認可の有無を読み取れないまま合格にしない
            issues.append(Issue(aggregate.path, f"操作 {operation_id} のエンドポイントの登録(MapGet など)を読み取れません: {code_dir}"))
            continue
        actual = mapped[handler] | group_policies
        wanted = expected.get(operation_id, set())
        if actual != wanted:
            issues.append(
                Issue(
                    aggregate.path,
                    f"操作 {operation_id} の権限ポリシーが設計書とコードで異なります: "
                    f"設計書 {sorted(wanted) or 'なし'} コード {sorted(actual) or 'なし'}",
                )
            )
    return issues


def check_screens_impl(screens: list[ScreenDoc], screen_root: Path) -> list[Issue]:
    """画面設計書の画面 ID(SCR-xxx-nnn)が、画面の実装のソースにコメントなどで書かれていることを検査する。

    設計書にない画面 ID を実装が参照している場合も報告する。
    `code-status: planned` の画面は、実装がなくてもよい。
    """
    if not screen_root.is_dir():
        return [Issue(screen_root, "画面の実装フォルダがありません")]
    referenced: dict[str, Path] = {}
    for directory, dir_names, file_names in os.walk(screen_root):
        dir_names[:] = [name for name in dir_names if name not in SCREEN_SOURCE_EXCLUDED_DIRS]
        for file_name in sorted(file_names):
            path = Path(directory) / file_name
            if path.suffix in SCREEN_SOURCE_SUFFIXES:
                for screen_id in SCREEN_ID.findall(path.read_text(encoding="utf-8", errors="ignore")):
                    referenced.setdefault(screen_id, path)
    defined = {screen.meta.get("id", screen.path.stem) for screen in screens}
    issues = [
        Issue(screen.path, f"画面の実装がありません: {screen.meta.get('id')} ({screen_root} 配下のソースに画面 ID を書いてください)")
        for screen in screens
        if screen.meta.get("code-status") != "planned" and screen.meta.get("id") not in referenced
    ]
    issues.extend(
        Issue(path, f"設計書にない画面 ID を参照しています: {screen_id}")
        for screen_id, path in sorted(referenced.items())
        if screen_id not in defined
    )
    return issues


def _check_invariants(aggregates: list[AggregateDoc]) -> list[Issue]:
    """不変条件(INV-xxx)の書式・重複と、本文からの参照の検査。"""
    issues: list[Issue] = []
    defined: set[str] = set()
    for aggregate in aggregates:
        invariants, invalid = parse_invariants(aggregate.text)
        issues.extend(Issue(aggregate.path, f"不変条件は「- INV-xxx-nnn: 条件」の形で書いてください: {line}") for line in invalid)
        for invariant_id, _ in invariants:
            if invariant_id in defined:
                issues.append(Issue(aggregate.path, f"不変条件の ID が重複しています: {invariant_id}"))
            defined.add(invariant_id)
    for aggregate in aggregates:
        for invariant_id in sorted(set(INVARIANT_ID.findall(aggregate.text)) - defined):
            issues.append(Issue(aggregate.path, f"定義されていない不変条件を参照しています: {invariant_id}"))
    return issues


def _check_examples(aggregates: list[AggregateDoc]) -> list[Issue]:
    """具体例(EX-xxx)の書式と、ID の重複の検査。"""
    issues: list[Issue] = []
    defined: set[str] = set()
    for aggregate in aggregates:
        examples, invalid = parse_examples(aggregate.text)
        issues.extend(Issue(aggregate.path, f"具体例は「**EX-xxx-nnn 具体例**(前提)」の形で書いてください: {line}") for line in invalid)
        for example_id, _ in examples:
            if example_id in defined:
                issues.append(Issue(aggregate.path, f"具体例の ID が重複しています: {example_id}"))
            defined.add(example_id)
    return issues


def _row_label(row_id: str) -> str:
    if row_id.startswith("OP-") and "/" not in row_id:
        return "業務ルール"
    return {"INV": "不変条件", "EX": "具体例", "OP": "更新に共通の決まり"}.get(row_id.split("-")[0], "判定表の行")


def check_tests(aggregates: list[AggregateDoc], test_root: Path) -> list[Issue]:
    """設計書の判定表(DT-xxx)の行・不変条件(INV-xxx)・具体例(EX-xxx)の行ごとに、テストケースがあることを検査する。

    front matter に rule-tests: required がある塊は、操作の業務ルールの文ごとにも検査する。
    """
    cases = [
        case
        for path in sorted(test_root.rglob("*.cs"))
        for case in parse_test_cases(path, path.read_text(encoding="utf-8", errors="ignore"))
    ]
    issues: list[Issue] = []
    defined: dict[str, list[tuple[str, ...]]] = {}
    for aggregate in aggregates:
        tables = parse_decision_tables(aggregate.text)
        tables.update({key: [invariant_row(sentence)] for key, sentence in parse_invariants(aggregate.text)[0]})
        tables.update(parse_examples(aggregate.text)[0])
        tables.update({key: [invariant_row(sentence)] for key, sentence in common_update_items(aggregate).items()})
        rules = {op.id: rows for op in aggregate.operations.values() if (rows := parse_rules(op.sections.get("業務ルール", "")))}
        if (rule_tests := aggregate.meta.get("rule-tests")) == "required":
            tables.update(rules)
        elif rule_tests is not None:
            issues.append(Issue(aggregate.path, f"front matter の rule-tests に書けるのは required だけです: {rule_tests}"))
        defined.update({**rules, **tables})
        if aggregate.meta.get("code-status") == "planned":
            continue  # 未実装の塊はテストもない
        for dt_id, rows in tables.items():
            if not rows:
                issues.append(Issue(aggregate.path, f"{'具体例の表' if dt_id.startswith('EX-') else '判定表'}に行がありません: {dt_id}"))
            covered = {case.row for case in cases if case.dt_id == dt_id}
            issues.extend(
                Issue(aggregate.path, f"{_row_label(dt_id)}に対応するテストがありません: {format_row(dt_id, row)}")
                for row in rows
                if row not in covered
            )
    for case in cases:
        comment = f"{case.line} 行目: {format_row(case.dt_id, case.row)}"
        if case.row not in defined.get(case.dt_id, []):
            label = _row_label(case.dt_id)
            message = "テストに書かれた行が判定表にありません" if label == "判定表の行" else f"テストに書かれた{label}が設計書にありません"
            issues.append(Issue(case.path, f"{message}: {comment}"))
        elif case.body is None:
            issues.append(Issue(case.path, f"{_row_label(case.dt_id)}のコメントは、[Fact] / [Theory] / [InlineData] の直前に書いてください: {comment}"))
        elif case.skipped:
            issues.append(Issue(case.path, f"{_row_label(case.dt_id)}のテストがスキップされています: {comment}"))
        else:
            issues.extend(
                Issue(case.path, f"テストが{'業務ルールのエラーコード' if _row_label(case.dt_id) == '業務ルール' else '判定表の結果'}を確かめていません({code}): {comment}")
                for code in sorted(error_codes(" ".join(case.row)) - error_codes(case.body))
            )
            if case.dt_id.startswith("EX-"):
                issues.extend(
                    Issue(case.path, f"テストが具体例の値を使っていません({value}): {comment}")
                    for value in missing_example_values(case.row, case.body)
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
        doc_code_tokens = {error.code for error in aggregate.errors}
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
        issues.extend(_check_messages(aggregate, cs_text))
        issues.extend(_check_endpoints(aggregate, code_dir))
        issues.extend(_check_endpoint_policies(aggregate, code_dir))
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


def _check_definitions(aggregate: AggregateDoc) -> list[Issue]:
    """エラーコードの一覧と、状態の定義表(コードの生成元)の検査。"""
    issues: list[Issue] = []
    # 塊の設計書は <docs>/ssot/aggregates/ にある
    list_path = error_list_path(aggregate.path.parents[2])
    seen_identifiers: set[str] = set()
    rules = [operation.sections.get("業務ルール", "") for operation in aggregate.operations.values()]
    used = referenced_error_codes("\n".join([common_update_section(aggregate.text) or "", *rules]))
    for error in aggregate.errors:
        if not ERROR_CODE.fullmatch(error.code):
            issues.append(Issue(list_path, f"エラーコードの書式が不正です: {error.code}"))
        elif error.code not in used:
            issues.append(Issue(list_path, f"エラーになる条件が業務ルールに書かれていません: {aggregate.id} {error.code}"))
        if not valid_identifier(error.identifier):
            issues.append(Issue(list_path, f"エラーの識別子が C# の PascalCase ではありません: {error.code} = {error.identifier!r}"))
        if error.identifier in seen_identifiers:
            issues.append(Issue(list_path, f"エラーの識別子が重複しています: {error.identifier}"))
        seen_identifiers.add(error.identifier)
        if not error.message:
            issues.append(Issue(list_path, f"エラーのメッセージが空です: {error.code}"))
    # 本文(判定表のセルなど)に書かれたエラーコードは、すべて一覧で定義する
    for code in sorted(referenced_error_codes(aggregate.text) - {error.code for error in aggregate.errors}):
        issues.append(Issue(aggregate.path, f"エラーコードの一覧にありません({list_path.name} の {aggregate.id} の節に追加してください): {code}"))
    if parse_error_definitions(aggregate.text):
        issues.append(Issue(aggregate.path, f"エラーコードの表は、塊の設計書ではなく {list_path.name} に書いてください"))

    states = parse_state_definitions(aggregate.text)
    if states:
        seen_state_identifiers: set[str] = set()
        for state in states:
            if not valid_identifier(state.identifier):
                issues.append(Issue(aggregate.path, f"状態の識別子が C# の PascalCase ではありません: {state.name} = {state.identifier!r}"))
            if state.identifier in seen_state_identifiers:
                issues.append(Issue(aggregate.path, f"状態の識別子が重複しています: {state.identifier}"))
            seen_state_identifiers.add(state.identifier)
        diagram = parse_doc_states(aggregate.text)
        table = {state.name for state in states}
        for name in sorted(diagram - table):
            issues.append(Issue(aggregate.path, f"状態遷移図の状態が状態の表にありません: {name}"))
        for name in sorted(table - diagram):
            issues.append(Issue(aggregate.path, f"状態の表の状態が状態遷移図にありません: {name}"))
    issues.extend(_check_transitions(aggregate))
    return issues


def common_update_section(text: str) -> str | None:
    match = COMMON_UPDATE_SECTION.search(text)
    return match.group(1) if match else None


def common_update_items(aggregate: AggregateDoc) -> dict[str, str]:
    """この塊の操作に当てはまる、更新に共通の決まりを「操作 ID/決まりの ID」→ 本文で返す。

    当てはまるかどうかは、ルートのテーブルへの操作(INSERT・UPDATE)で決める。操作を追加したときに、書き忘れが起きないようにするため。
    """
    items: dict[str, str] = {}
    for operation in aggregate.operations.values() if aggregate.common else ():
        for group_id in sorted(_common_update_groups(aggregate, operation)):
            group = aggregate.common.operations.get(group_id)
            for line in group.sections.get("データ更新仕様", "").splitlines() if group else ():
                if match := COMMON_ITEM.match(line):
                    items[f"{operation.id}/{match.group(1)}"] = match.group(2).strip()
    return items


def _common_update_groups(aggregate: AggregateDoc, operation: Operation) -> set[str]:
    return {
        group_id
        for headers, rows in extract_tables(operation.sections.get("データ更新仕様", ""))
        for row in rows
        if primary_table_name(row.get("テーブル", "")) == aggregate.meta.get("root")
        for action, group_id in COMMON_UPDATE_GROUPS.items()
        if action in row.get("操作", "").upper()
    }


def _check_common_updates(aggregates: list[AggregateDoc]) -> list[Issue]:
    """更新に共通の決まりの書式と、塊の設計書での使い方を検査する。"""
    common = aggregates[0].common if aggregates else None
    if common is None:
        return [Issue(aggregates[0].path, "更新に共通の決まり(ssot/updates-common.md)がありません")] if aggregates else []
    issues: list[Issue] = []
    for group_id in COMMON_UPDATE_GROUPS.values():
        group = common.operations.get(group_id)
        lines = [line for line in group.sections.get("データ更新仕様", "").splitlines() if line.strip()] if group else []
        if not lines:
            issues.append(Issue(common.path, f"更新に共通の決まりがありません: {group_id}#データ更新仕様"))
        ids = [match.group(1) if (match := COMMON_ITEM.match(line)) else "" for line in lines]
        issues.extend(
            Issue(common.path, f"更新に共通の決まりは「- {group_id}-01: 内容」の形で、重複しない ID で書いてください: {line}")
            for line, item_id in zip(lines, ids)
            if not item_id.startswith(f"{group_id}-") or ids.count(item_id) > 1
        )
    issues.extend(
        Issue(common.path, f"画面や API の方式に依存する用語があります: {line} 行目 {word}")
        for line, word in find_method_terms(common.text, AGGREGATE_ALLOWED_SECTIONS)
    )
    for aggregate in aggregates:
        expanded, expand_issues = expand_aggregate(aggregate)
        issues.extend(expand_issues)
        if not expand_issues and expanded != aggregate.text:
            issues.append(Issue(aggregate.path, "ssot マーカー展開が最新ではありません (docsync expand を実行してください)"))
        for operation in aggregate.operations.values():
            for section in ("業務ルール", "データ更新仕様", "事後条件・排他"):
                issues.extend(
                    Issue(aggregate.path, f"更新に共通の決まりは書かないでください(違うことだけを「- 例外: 内容」で書く): {operation.id} {line.strip()}")
                    for line in operation.sections.get(section, "").splitlines()
                    if COMMON_UPDATE_WORD.search(line) and not line.startswith("- 例外: ")
                )
        if not any("COM-UPD-002" in _common_update_groups(aggregate, operation) for operation in aggregate.operations.values()):
            continue
        section = common_update_section(aggregate.text) or ""
        if "ssot:begin COM-UPD-002#業務ルール" not in section:
            issues.append(Issue(aggregate.path, "登録済みの内容を変える操作があるため、「## 更新に共通の決まり」の節に COM-UPD-002#業務ルール を展開してください"))
        conflict = {error.code for error in aggregate.errors if error.identifier == "ConcurrencyConflict"}
        if not conflict or referenced_error_codes(section) != conflict:
            issues.append(Issue(aggregate.path, "「## 更新に共通の決まり」の節に、排他エラー(識別子 ConcurrencyConflict)のコードを書いてください"))
    return issues


def _heading_of(lines: list[str], index: int) -> str:
    """その行を含む節(## か ####)の名前を返す。"""
    for line in reversed(lines[:index]):
        if match := re.match(r"^(?:##|####) (.+?)\s*$", line):
            return match.group(1)
    return ""


def _comparable(line: str) -> str:
    """書き写しを見つけるための形。塊ごとに言い換えた語をそろえ、用語の表の行は用語だけで比べる。"""
    if line.startswith("|"):
        return f"用語: {line.split('|')[1].strip()}"
    return re.sub(r"勤務予定|勤務実績|予定|実績", "勤務", line.strip())


def _check_shared(aggregates: list[AggregateDoc]) -> list[Issue]:
    """いくつかの塊に共通の決まりが、対象の塊にもれなく展開され、書き写されていないことを検査する。"""
    if not aggregates:
        return []
    issues: list[Issue] = []
    known = {aggregate.id for aggregate in aggregates}
    for shared in load_shared(aggregates[0].path.parents[2]):
        if not shared.applies:
            issues.append(Issue(shared.path, "front matter の applies に、対象の塊の ID を書いてください"))
        issues.extend(Issue(shared.path, f"applies に書かれた塊がありません: {item}") for item in shared.applies if item not in known)
        issues.extend(
            Issue(shared.path, f"画面や API の方式に依存する用語があります: {line} 行目 {word}")
            for line, word in find_method_terms(shared.text, AGGREGATE_ALLOWED_SECTIONS)
        )
    for aggregate in aggregates:
        lines = aggregate.text.splitlines()
        markers = parse_markers(aggregate.path, lines)
        expanded = {i for marker in markers for i in range(marker.start_line, marker.end_line + 1)}
        placed = {(m.operation_id, m.section) for m in markers if _heading_of(lines, m.start_line) == m.section}
        for shared in aggregate.shared:
            for group_id, group in shared.operations.items():
                for section, body in group.sections.items():
                    if section == "実装への注記":
                        continue
                    if (group_id, section) not in placed:
                        issues.append(Issue(aggregate.path, f"「{section}」の節に、共通の決まりを展開してください: {group_id}#{section}"))
                    rows = [line for line in body.splitlines() if line.startswith("- ") or line.startswith("| ")]
                    copied = {_comparable(line) for line in rows} - {"用語: 用語"}
                    issues.extend(
                        Issue(aggregate.path, f"共通の決まりと同じ内容が書かれています。マーカーの外の行を削除してください: {line.strip()}")
                        for index, line in enumerate(lines)
                        if index not in expanded
                        and (line.startswith("- ") or (line.startswith("| ") and _heading_of(lines, index) == "用語"))
                        and _comparable(line) in copied
                    )
    return issues


def _check_error_list(aggregates: list[AggregateDoc]) -> list[Issue]:
    """エラーコードの一覧全体で、コードの重複と、対応する塊のない定義がないことを検査する。"""
    if not aggregates:
        return []
    path = error_list_path(aggregates[0].path.parents[2])
    if not path.is_file():
        return [Issue(path, "エラーコードの一覧がありません")]
    listed = parse_error_list(path.read_text(encoding="utf-8"))
    known = {aggregate.id for aggregate in aggregates}
    issues = [
        Issue(path, f"塊の節(## AGG-xxx-nnn 名前)に書かれていないエラーコードです: {error.code}")
        for aggregate_id, errors in listed.items()
        if aggregate_id not in known
        for error in errors
    ]
    codes = [error.code for errors in listed.values() for error in errors]
    issues.extend(Issue(path, f"エラーコードの定義が重複しています: {code}") for code in sorted({c for c in codes if codes.count(c) > 1}))
    return issues


def _check_value_sets(aggregate: AggregateDoc) -> list[Issue]:
    """値の集合の表の検査。同じ名前の列を持つ判定表のセルとも照合する(複数の値は「・」区切り)。"""
    issues: list[Issue] = []
    reserved = {"Errors", "Status", "Policies"}
    for value_set in parse_value_sets(aggregate.text):
        label = f"値の集合 {value_set.name}"
        if not valid_identifier(value_set.identifier) or value_set.identifier in reserved:
            issues.append(Issue(aggregate.path, f"{label} の識別子を C# の型名に使えません: {value_set.identifier!r}"))
        if not value_set.values:
            issues.append(Issue(aggregate.path, f"{label} の表がありません(「{value_set.name} | 識別子 | DB 保存値」の表を書いてください)"))
            continue
        for field, items in (
            ("値", [v.name for v in value_set.values]),
            ("識別子", [v.identifier for v in value_set.values]),
            ("DB 保存値", [v.value for v in value_set.values]),
        ):
            if "" in items or len(set(items)) != len(items):
                issues.append(Issue(aggregate.path, f"{label} の{field}が空か重複しています"))
        for value in value_set.values:
            if not valid_identifier(value.identifier):
                issues.append(Issue(aggregate.path, f"{label} の識別子が C# の PascalCase ではありません: {value.name} = {value.identifier!r}"))
        used = {
            name
            for headers, rows in extract_tables(aggregate.text)
            if value_set.name in headers and "識別子" not in headers
            for row in rows
            for name in row[value_set.name].split("・")
            if name != "-"
        }
        defined = {v.name for v in value_set.values}
        for name in sorted(used - defined):
            issues.append(Issue(aggregate.path, f"判定表の値が{label} の表にありません: {name}"))
        for name in sorted(defined - used):
            issues.append(Issue(aggregate.path, f"{label} の値がどの判定表にもありません: {name}"))
    return issues


def check_policies(aggregates: list[AggregateDoc]) -> list[Issue]:
    """権限の表(ポリシー定数と初期データの SQL の生成元)の検査。"""
    issues: list[Issue] = []
    defined: dict[str, Path] = {}
    for aggregate in aggregates:
        identifiers: set[str] = set()
        for policy in parse_policy_definitions(aggregate.text):
            if not POLICY_TOKEN.fullmatch(policy.name):
                issues.append(Issue(aggregate.path, f"ポリシー名に使えない文字があります: {policy.name!r}"))
            if policy.name in defined:
                issues.append(Issue(aggregate.path, f"ポリシーの定義が重複しています: {policy.name} (初出: {defined[policy.name]})"))
            defined.setdefault(policy.name, aggregate.path)
            if not valid_identifier(policy.identifier):
                issues.append(Issue(aggregate.path, f"ポリシーの識別子が C# の PascalCase ではありません: {policy.name} = {policy.identifier!r}"))
            if policy.identifier in identifiers:
                issues.append(Issue(aggregate.path, f"ポリシーの識別子が重複しています: {policy.identifier}"))
            identifiers.add(policy.identifier)
            if not policy.roles:
                issues.append(Issue(aggregate.path, f"ポリシーのロールが空です: {policy.name}"))
            if len(set(policy.roles)) != len(policy.roles):
                issues.append(Issue(aggregate.path, f"ポリシーのロールが重複しています: {policy.name}"))
            for role in policy.roles:
                if not POLICY_TOKEN.fullmatch(role):
                    issues.append(Issue(aggregate.path, f"ロール名に使えない文字があります: {policy.name} = {role!r}"))
            if not policy.operations:
                issues.append(Issue(aggregate.path, f"ポリシーの対象操作が空です: {policy.name}"))
            for operation_id in policy.operations:
                operation = aggregate.operations.get(operation_id)
                if operation is None:
                    issues.append(Issue(aggregate.path, f"ポリシーの対象操作がこの塊にありません: {policy.name} = {operation_id}"))
                elif not any(f"`{policy.name}`" in operation.sections.get(name, "") for name in ("業務ルール", "実装への注記")):
                    issues.append(Issue(aggregate.path, f"{operation_id} の業務ルールか実装への注記に、事前条件のポリシー `{policy.name}` が書かれていません"))
    return issues


def _check_independence(aggregates: list[AggregateDoc], screens: list[ScreenDoc]) -> list[Issue]:
    targets = [(a, AGGREGATE_ALLOWED_SECTIONS, "処理方式の文書") for a in aggregates]
    targets += [(s, SCREEN_ALLOWED_SECTIONS, "「## 実装」の節") for s in screens]
    if screens and screens[0].common:
        targets.append((screens[0].common, AGGREGATE_ALLOWED_SECTIONS, "「## 実装」の節"))
    return [
        Issue(doc.path, f"画面や API の方式に依存する用語があります。「権限エラー」のように結果で書くか、{place}に移してください: {line} 行目 {word}")
        for doc, allowed, place in targets
        for line, word in find_method_terms(doc.text, allowed)
    ]


def _check_common(screens: list[ScreenDoc]) -> list[Issue]:
    """画面に共通の振る舞いの書式と、どの画面も使っていない組がないことを検査する。"""
    common = screens[0].common if screens else None
    if common is None:
        return []
    issues: list[Issue] = []
    used = {marker.operation_id for screen in screens for marker in screen.markers}
    seen: set[str] = set()
    for group_id, group in common.operations.items():
        if group_id not in used:
            issues.append(Issue(common.path, f"共通の振る舞いの組を使う画面がありません: {group_id}"))
        for line in group.sections.get(COMMON_SECTION, "").splitlines():
            match = COMMON_ITEM.match(line)
            if line.strip() and (match is None or not match.group(1).startswith(f"{group_id}-")):
                issues.append(Issue(common.path, f"共通の振る舞いは「- {group_id}-01: 内容」の形で書いてください: {line}"))
            elif match and match.group(1) in seen:
                issues.append(Issue(common.path, f"共通の振る舞いの ID が重複しています: {match.group(1)}"))
            elif match:
                seen.add(match.group(1))
    return issues


def check_docs(aggregates: list[AggregateDoc], screens: list[ScreenDoc]) -> list[Issue]:
    issues: list[Issue] = []
    for aggregate in aggregates:
        issues.extend(_check_definitions(aggregate))
        issues.extend(_check_value_sets(aggregate))
        issues.extend(Issue(aggregate.path, message) for message in check_decision_coverage(aggregate.text))
    issues.extend(_check_error_list(aggregates))
    issues.extend(check_policies(aggregates))
    issues.extend(_check_aggregate_ids(aggregates))
    issues.extend(_check_tables(aggregates))
    issues.extend(_check_screens(aggregates, screens))
    issues.extend(_check_common(screens))
    issues.extend(_check_common_updates(aggregates))
    issues.extend(_check_shared(aggregates))
    issues.extend(check_open_items(aggregates))
    issues.extend(_check_invariants(aggregates))
    issues.extend(_check_examples(aggregates))
    issues.extend(_check_independence(aggregates, screens))
    return issues
