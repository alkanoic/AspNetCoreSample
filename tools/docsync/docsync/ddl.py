"""ER(A5:ER)から PostgreSQL の DDL を生成する。

A5:SQL Mk-2 の「DDL を作成」と同じ書式にする。どちらから出力しても、同じ DDL になる。
書式は A5:SQL Mk-2 の実際の出力(tests/fixtures)に合わせている。出力の見本がない設定は、推測せずエラーにする。
"""

from __future__ import annotations

import csv
from pathlib import Path
import re

from .parser import ParseError

# DDL のファイルがまだないときに付ける先頭の説明文。既存のファイルの説明文(出力日時など)は書き換えない
DEFAULT_HEADER = """\
-- RDBMS Type   : PostgreSQL
-- Application  : DocSync (docsync ddl)

/*
  er.a5er から生成しています。直接編集しないでください。
*/

"""
HEADER_END = "*/\n\n"

# 出力の書式を決める設定。見本と違う値では、同じ書式になる保証がない
MANAGER_SETTINGS = {"RDBMSTypeName": "PostgreSQL", "CreateFk": "1", "SqlSeparator": "0", "UpperCaseKeyword": "1"}
# 図の見た目だけに関わり、DDL に出ない項目
ENTITY_LAYOUT = {"Page", "Left", "Top", "Width", "Height", "EffectMode", "Color", "BkColor", "ModifiedDateTime", "Position", "ZOrder"}
RELATION_LAYOUT = {
    "Cardinarity1", "Cardinarity2", "Position", "Dependence", "Caption", "LineMode",
    "Bar1", "Bar2", "Bar3", "TermPos1", "TermPos2", "ZOrder", "ModifiedDateTime",
}  # fmt: skip
NAME = re.compile(r"\w+")
TYPE = re.compile(r"[A-Za-z][A-Za-z0-9 ]*(\(\d+(,\d+)?\))?")

Section = tuple[str, list[tuple[str, str]]]


def _read_sections(path: Path) -> list[Section]:
    sections: list[Section] = []
    for line in path.read_text(encoding="utf-8-sig").splitlines():
        if match := re.fullmatch(r"\[(\w+)\]", line):
            sections.append((match.group(1), []))
        elif sections and line:
            key, _, value = line.partition("=")
            sections[-1][1].append((key, value))
    return sections


class _Generator:
    def __init__(self, path: Path) -> None:
        self.path = path
        self.manager: dict[str, str] = {}
        self.tables: list[str] = []
        self.foreign_keys: list[str] = []
        self.comments: list[str] = []
        self.foreign_key_counts: dict[str, int] = {}

    def fail(self, message: str) -> ParseError:
        return ParseError(f"{self.path}: {message} (DDL の生成が未対応です。A5:SQL Mk-2 の出力を見本にして docsync/ddl.py に追加してください)")

    def name(self, value: str, where: str) -> str:
        if not NAME.fullmatch(value):
            raise self.fail(f"{where} の名前 {value!r}")
        return value

    def text(self, value: str, where: str) -> str:
        if not value or "'" in value:
            raise self.fail(f"{where} の論理名 {value!r}")
        return value

    def constraint(self, setting: str, table: str, number: int = 0) -> str:
        return self.name(self.manager.get(setting, "").replace("%0:s", table).replace("%1:d", str(number)), setting)

    def add_manager(self, items: list[tuple[str, str]]) -> None:
        self.manager = dict(items)
        for key, expected in MANAGER_SETTINGS.items():
            if self.manager.get(key) != expected:
                raise self.fail(f"ER 図の設定 {key}={self.manager.get(key)}")

    def add_entity(self, items: list[tuple[str, str]]) -> None:
        values = dict(items)
        table = self.name(values.get("PName", ""), "テーブル")
        logical = self.text(values.get("LName", ""), table)
        columns: list[str] = []
        keys: list[tuple[int, str]] = []
        indexes = ""
        comments = f"COMMENT ON TABLE {table} IS '{logical}';\n"
        for key, value in items:
            if key == "Field":
                label, column, type_, not_null, order, default, comment, _color, *rest = next(csv.reader([value]))
                where = f"{table}.{self.name(column, table)}"
                if not TYPE.fullmatch(type_) or not_null not in ("", "NOT NULL"):
                    raise self.fail(f"{where} の型 {type_!r} {not_null!r}")
                if default or comment or any(rest):
                    raise self.fail(f"{where} の既定値・コメント・オプション")
                columns.append(" ".join(filter(None, (column, type_, not_null))))
                if order:
                    keys.append((int(order), column))
                comments += f"COMMENT ON COLUMN {where} IS '{self.text(label, where)}';\n"
            elif key == "Index":
                index, _, definition = value.partition("=")
                unique, *names = definition.split(",")
                if unique not in ("0", "1") or not names:
                    raise self.fail(f"{table} の索引 {value!r}")
                names = [self.name(name, f"索引 {index}") for name in names]
                indexes += f"CREATE {'UNIQUE ' if unique == '1' else ''}INDEX {self.name(index, table)}\n  ON {table}({', '.join(names)});\n\n"
            elif key in ("PName", "LName") or key in ENTITY_LAYOUT:
                continue
            elif value:
                raise self.fail(f"{table} の {key}={value}")
        if not columns:
            raise self.fail(f"{table} に列がないこと")
        if keys:
            primary = ",".join(column for _, column in sorted(keys))
            columns.append(f"CONSTRAINT {self.constraint('DefaultPkName', table)} PRIMARY KEY ({primary})")
        body = "\n  , ".join(columns)
        self.tables.append(f"-- {logical}\n-- * RestoreFromTempTable\nCREATE TABLE {table} (\n  {body}\n) ;\n\n{indexes}")
        self.comments.append(comments + "\n")

    def add_relation(self, items: list[tuple[str, str]]) -> None:
        values = dict(items)
        parent, child = (self.name(values.get(key, ""), "関連") for key in ("Entity1", "Entity2"))
        where = f"{child} から {parent} への関連"
        parent_column, child_column = (self.name(values.get(key, ""), where) for key in ("Fields1", "Fields2"))
        if (values.get("RelationType1"), values.get("RelationType2")) != ("2", "3"):
            raise self.fail(f"{where}の種類 {values.get('RelationType1')}-{values.get('RelationType2')}")
        known = {"Entity1", "Entity2", "Fields1", "Fields2", "RelationType1", "RelationType2"} | RELATION_LAYOUT
        for key, value in items:
            if key not in known and value:
                raise self.fail(f"{where}の {key}={value}")
        number = self.foreign_key_counts[child] = self.foreign_key_counts.get(child, 0) + 1
        self.foreign_keys.append(
            f"ALTER TABLE {child}\n  ADD CONSTRAINT {self.constraint('DefaultFkName', child, number)}"
            f" FOREIGN KEY ({child_column}) REFERENCES {parent}({parent_column});\n\n"
        )


def render_ddl(er_path: Path) -> tuple[str, int]:
    """DDL(先頭の説明文を除く)と、テーブルの数を返す。"""
    generator = _Generator(er_path)
    sections = _read_sections(er_path)
    if not sections or sections[0][0] != "Manager":
        raise ParseError(f"{er_path}: A5:ER のファイルとして読み取れません")
    handlers = {"Manager": generator.add_manager, "Entity": generator.add_entity, "Relation": generator.add_relation}
    for kind, items in sections:
        if kind not in handlers:
            raise generator.fail(f"ER 図の [{kind}]")
        handlers[kind](items)
    if not generator.tables:
        raise ParseError(f"{er_path}: テーブルを 1 つも読み取れません")
    return "".join(generator.tables + generator.foreign_keys + generator.comments), len(generator.tables)


def split_header(text: str) -> tuple[str, str]:
    """DDL を、先頭の説明文(出力日時などが入る)と本体に分ける。改行コードの違いは無視する。"""
    text = text.removeprefix("\ufeff").replace("\r\n", "\n")
    if not text.startswith("--") or HEADER_END not in text:
        return "", text
    header, _, body = text.partition(HEADER_END)
    return header + HEADER_END, body
