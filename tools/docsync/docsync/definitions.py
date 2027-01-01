"""設計書の表から、コードの定数の定義(エラーコード・状態・権限ポリシー・値の集合)を読み取る。"""

from __future__ import annotations

from dataclasses import dataclass
import re

from .parser import ERROR_CODE, OPERATION_ID, AggregateDoc, extract_tables

ERROR_HEADERS = ["コード", "識別子", "メッセージ"]
STATE_HEADERS = ["状態", "識別子", "DB 保存値"]
POLICY_HEADERS = ["ポリシー", "識別子", "対象操作", "ロール"]
# 操作を呼べるかどうかではなく、本人以外の従業員も対象にできるかどうかを決めるポリシーの表
ALL_EMPLOYEES_HEADERS = ["ポリシー", "識別子", "全従業員を対象にできる操作", "ロール"]
# 設計書の index.md に書く、役割の業務上の名前とロールの対応表
ROLE_HEADERS = ["役割", "ロール"]
# 「## 値の集合」の節の見出し。 ### DifferenceType 差異区分
VALUE_SET_SECTION = re.compile(r"^## 値の集合\s*$(.*?)(?=^## |\Z)", re.MULTILINE | re.DOTALL)
VALUE_SET_HEADING = re.compile(r"^###[ \t]+(\S+)[ \t]+(.+?)[ \t]*$", re.MULTILINE)
# ポリシー名・ロール名に使える文字。SQL と C# の文字列にそのまま埋め込むため、引用符などを許さない
POLICY_TOKEN = re.compile(r"[A-Za-z0-9_.-]+")
# C# の識別子(PascalCase)。生成するコードの定数名になる
CSHARP_IDENTIFIER = re.compile(r"^[A-Z][A-Za-z0-9]*$")
CSHARP_KEYWORDS = {"abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class",
                   "const", "continue", "decimal", "default", "delegate", "do", "double", "else", "enum", "event",
                   "explicit", "extern", "false", "finally", "fixed", "float", "for", "foreach", "goto", "if",
                   "implicit", "in", "int", "interface", "internal", "is", "lock", "long", "namespace", "new",
                   "null", "object", "operator", "out", "override", "params", "private", "protected", "public",
                   "readonly", "ref", "return", "sbyte", "sealed", "short", "sizeof", "stackalloc", "static",
                   "string", "struct", "switch", "this", "throw", "true", "try", "typeof", "uint", "ulong",
                   "unchecked", "unsafe", "ushort", "using", "virtual", "void", "volatile", "while"}


@dataclass(frozen=True)
class ErrorDefinition:
    code: str
    identifier: str
    message: str


@dataclass(frozen=True)
class StateDefinition:
    name: str
    identifier: str
    value: str


@dataclass(frozen=True)
class PolicyDefinition:
    name: str
    identifier: str
    operations: tuple[str, ...]
    roles: tuple[str, ...]
    all_employees: bool = False


@dataclass(frozen=True)
class ValueSetDefinition:
    identifier: str
    name: str
    values: tuple[StateDefinition, ...]


def parse_error_definitions(text: str) -> list[ErrorDefinition]:
    """「コード | 識別子 | メッセージ」の表をすべて集め、文書の出現順に返す。"""
    definitions: list[ErrorDefinition] = []
    for headers, rows in extract_tables(text):
        if headers == ERROR_HEADERS:
            definitions.extend(
                ErrorDefinition(row["コード"], row["識別子"], row["メッセージ"]) for row in rows
            )
    return definitions


def parse_state_definitions(text: str) -> list[StateDefinition]:
    """「状態 | 識別子 | DB 保存値」の表を返す。"""
    definitions: list[StateDefinition] = []
    for headers, rows in extract_tables(text):
        if headers == STATE_HEADERS:
            definitions.extend(
                StateDefinition(row["状態"], row["識別子"], row["DB 保存値"].strip("`")) for row in rows
            )
    return definitions


def parse_policy_definitions(text: str) -> list[PolicyDefinition]:
    """「ポリシー | 識別子 | 対象操作 | ロール」と「… | 全従業員を対象にできる操作 | …」の表を返す。

    操作とロールはカンマ区切り。
    """
    definitions: list[PolicyDefinition] = []
    for headers, rows in extract_tables(text):
        if headers in (POLICY_HEADERS, ALL_EMPLOYEES_HEADERS):
            definitions.extend(
                PolicyDefinition(
                    row["ポリシー"].strip("`"),
                    row["識別子"],
                    tuple(OPERATION_ID.findall(row[headers[2]])),
                    tuple(role for cell in row["ロール"].split(",") if (role := cell.strip().strip("`"))),
                    headers == ALL_EMPLOYEES_HEADERS,
                )
                for row in rows
            )
    return definitions


def parse_role_names(text: str) -> list[tuple[str, str]]:
    """「役割 | ロール」の表から、(ロール, 業務上の名前)を返す。"""
    return [(row["ロール"].strip("`"), row["役割"]) for headers, rows in extract_tables(text) if headers == ROLE_HEADERS for row in rows]


def parse_value_sets(text: str) -> list[ValueSetDefinition]:
    """「## 値の集合」の節から、見出し「### 識別子 名前」と「名前 | 識別子 | DB 保存値」の表の組を返す。

    表が読めない集合は、値が空のまま返す(検査で報告する)。
    """
    section = VALUE_SET_SECTION.search(text)
    if section is None:
        return []
    parts = VALUE_SET_HEADING.split(section.group(1))[1:]
    definitions: list[ValueSetDefinition] = []
    for identifier, name, body in zip(parts[::3], parts[1::3], parts[2::3]):
        values = tuple(
            StateDefinition(row[name], row["識別子"], row["DB 保存値"].strip("`"))
            for headers, rows in extract_tables(body)
            if headers == [name, "識別子", "DB 保存値"]
            for row in rows
        )
        definitions.append(ValueSetDefinition(identifier, name, values))
    return definitions


def referenced_error_codes(text: str) -> set[str]:
    """本文のどこかに書かれているエラーコード(WRK-E001 形式)。"""
    return {f"{prefix}-E{number}" for prefix, number in ERROR_CODE.findall(text)}


def valid_identifier(identifier: str) -> bool:
    return bool(CSHARP_IDENTIFIER.match(identifier)) and identifier.lower() not in CSHARP_KEYWORDS


def definitions_of(aggregate: AggregateDoc) -> tuple[list[ErrorDefinition], list[StateDefinition]]:
    return parse_error_definitions(aggregate.text), parse_state_definitions(aggregate.text)
