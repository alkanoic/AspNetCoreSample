"""ER(A5:ER)・DDL(PostgreSQL)・EF モデル・文書の列の表を、同じ形に読み取って照合する。

ER → DDL → EF モデルの順に作られるため、それぞれ手前のものを正として比べる。
外部キーは照合しない。
"""

from __future__ import annotations

import csv
from dataclasses import dataclass, field
from pathlib import Path
import re

from .checks import Issue
from .parser import ParseError, extract_tables


@dataclass(frozen=True)
class Column:
    type: str
    not_null: bool
    comment: str


@dataclass
class Table:
    columns: dict[str, Column] = field(default_factory=dict)
    primary_key: tuple[str, ...] = ()
    # 索引名 → (一意か, 列)
    indexes: dict[str, tuple[bool, tuple[str, ...]]] = field(default_factory=dict)


@dataclass(frozen=True)
class Entity:
    table: str
    # プロパティ名 → C# の型。列に対応するものだけ
    properties: dict[str, str]


Schema = dict[str, Table]


def _type(value: str) -> str:
    return re.sub(r"\s+", "", value.lower())


def _names(value: str) -> tuple[str, ...]:
    return tuple(name.strip().lower() for name in value.split(","))


def parse_er(path: Path) -> Schema:
    schema: Schema = {}
    for block in re.split(r"^\[", path.read_text(encoding="utf-8-sig"), flags=re.M):
        if not block.startswith("Entity]"):
            continue
        table = Table()
        name = ""
        keys: list[tuple[int, str]] = []
        for line in block.splitlines():
            key, _, value = line.partition("=")
            if key == "PName":
                name = value.strip().lower()
            elif key == "Field":
                logical, column, type_, not_null, order = next(csv.reader([value]))[:5]
                table.columns[column.lower()] = Column(_type(type_), not_null.upper() == "NOT NULL", logical)
                if order:
                    keys.append((int(order), column.lower()))
            elif key == "Index":
                index, _, definition = value.partition("=")
                unique, *columns = definition.split(",")
                table.indexes[index.lower()] = (unique == "1", tuple(c.strip().lower() for c in columns))
        table.primary_key = tuple(column for _, column in sorted(keys))
        if name:
            schema[name] = table
    return schema


CREATE_TABLE = re.compile(r"CREATE TABLE (\w+) \(\n(.*?)\n\)", re.S | re.I)
CREATE_INDEX = re.compile(r"CREATE (UNIQUE )?INDEX (\w+)\s+ON (\w+)\s*\(([^)]*)\)", re.I)
COLUMN_COMMENT = re.compile(r"COMMENT ON COLUMN (\w+)\.(\w+) IS '((?:[^']|'')*)'", re.I)
DDL_COLUMN = re.compile(r"(\w+)\s+(\w+(?:\s*\([^)]*\))?)(\s+NOT NULL)?", re.I)
DDL_PRIMARY_KEY = re.compile(r"CONSTRAINT \w+ PRIMARY KEY\s*\(([^)]*)\)", re.I)


def parse_ddl(path: Path) -> Schema:
    text = path.read_text(encoding="utf-8-sig").replace("\r\n", "\n")
    comments = {(t.lower(), c.lower()): v.replace("''", "'") for t, c, v in COLUMN_COMMENT.findall(text)}
    schema: Schema = {}
    for name, body in CREATE_TABLE.findall(text):
        name = name.lower()
        table = schema[name] = Table()
        for line in body.splitlines():
            line = line.strip().removeprefix(",").strip()
            if match := DDL_PRIMARY_KEY.fullmatch(line):
                table.primary_key = _names(match.group(1))
            elif match := DDL_COLUMN.fullmatch(line):
                column = match.group(1).lower()
                table.columns[column] = Column(_type(match.group(2)), bool(match.group(3)), comments.get((name, column), ""))
            elif line:
                # 読めない行を黙って飛ばすと、照合が漏れる
                raise ParseError(f"{path}: {name} の定義を読み取れません: {line}")
    for unique, index, table_name, columns in CREATE_INDEX.findall(text):
        if table_name.lower() in schema:
            schema[table_name.lower()].indexes[index.lower()] = (bool(unique), _names(columns))
    return schema


EF_ENTITY = re.compile(r"modelBuilder\.Entity<(\w+)>\(entity =>\s*\{(.*?)\n        \}\);", re.S)
EF_KEY = re.compile(r"entity\.HasKey\(e => ([^)]*?)\)")
EF_INDEX = re.compile(r'entity\.HasIndex\(e => (.*?), "(\w+)"\)(\.IsUnique\(\))?')
EF_PROPERTY = re.compile(r"entity\.Property\(e => e\.(\w+)\)(.*?);", re.S)
CS_PROPERTY = re.compile(r"public ([\w?]+) (\w+) \{ get; set; \}")
CS_TYPES = {"int": "int", "bool": "boolean", "DateOnly": "date", "TimeOnly": "time", "DateTime": "timestampwithtimezone"}


def _ef_type(cs_type: str, configuration: str) -> str:
    base = cs_type.rstrip("?")
    if match := re.search(r'\.HasColumnType\("([^"]+)"\)', configuration):
        return _type(match.group(1)).replace("timestampwithouttimezone", "timestamp")
    if base == "string":
        match = re.search(r"\.HasMaxLength\((\d+)\)", configuration)
        return f"varchar({match.group(1)})" if match else "text"
    if base == "decimal":
        match = re.search(r"\.HasPrecision\((\d+), (\d+)\)", configuration)
        return f"decimal({match.group(1)},{match.group(2)})" if match else "decimal"
    return CS_TYPES.get(base, base)


def parse_ef(models: Path) -> tuple[Schema, dict[str, Entity]]:
    """dotnet ef dbcontext scaffold が生成した DbContext とエンティティを読み取る。"""
    contexts = sorted(models.glob("*Context.cs"))
    if len(contexts) != 1:
        raise ParseError(f"{models}: DbContext のファイルが 1 つではありません")
    schema: Schema = {}
    entities: dict[str, Entity] = {}
    for class_name, body in EF_ENTITY.findall(contexts[0].read_text(encoding="utf-8-sig").replace("\r\n", "\n")):
        table_name = re.search(r'\.ToTable\("(\w+)"', body)
        if table_name is None:
            raise ParseError(f"{contexts[0]}: {class_name} のテーブル名を読み取れません")
        types = {name: type_ for type_, name in CS_PROPERTY.findall((models / f"{class_name}.cs").read_text(encoding="utf-8-sig"))}
        configurations = dict(EF_PROPERTY.findall(body))
        column_of: dict[str, str] = {}
        for name, configuration in configurations.items():
            match = re.search(r'\.HasColumnName\("(\w+)"\)', configuration)
            if match is None or name not in types:
                raise ParseError(f"{contexts[0]}: {class_name}.{name} の列を読み取れません")
            column_of[name] = match.group(1).lower()

        def columns(expression: str) -> tuple[str, ...]:
            return tuple(column_of[name] for name in re.findall(r"e\.(\w+)", expression))

        key = EF_KEY.search(body)
        table = Table(primary_key=columns(key.group(1)) if key else ())
        for name, configuration in configurations.items():
            type_ = _ef_type(types[name], configuration)
            # 単独の int の主キーは、ValueGeneratedNever がなければ自動採番になる
            if type_ == "int" and table.primary_key == (column_of[name],) and ".ValueGeneratedNever()" not in configuration:
                type_ = "serial"
            comment = re.search(r'\.HasComment\("([^"]*)"\)', configuration)
            table.columns[column_of[name]] = Column(type_, not types[name].endswith("?"), comment.group(1) if comment else "")
        for expression, index, unique in EF_INDEX.findall(body):
            table.indexes[index.lower()] = (bool(unique), columns(expression))
        schema[table_name.group(1).lower()] = table
        entities[class_name] = Entity(table_name.group(1).lower(), {name: t for name, t in types.items() if name in column_of})
    return schema, entities


def _describe(column: Column) -> str:
    return f"{column.type}{' NOT NULL' if column.not_null else ''}「{column.comment}」"


def compare(expected: Schema, expected_name: str, actual: Schema, actual_name: str, path: Path) -> list[Issue]:
    """expected を正として、actual との違いを返す。path は直すべきファイル。"""
    issues: list[Issue] = []

    def names(kind: str, left: dict, right: dict) -> list[str]:
        issues.extend(Issue(path, f"{expected_name}の{kind}が{actual_name}にありません: {name}") for name in left if name not in right)
        issues.extend(Issue(path, f"{actual_name}の{kind}が{expected_name}にありません: {name}") for name in right if name not in left)
        return [name for name in left if name in right]

    def differ(what: str, left: object, right: object) -> None:
        if left != right:
            issues.append(Issue(path, f"{what} が{expected_name}と{actual_name}で異なります: {left} / {right}"))

    for name in names("テーブル", expected, actual):
        left, right = expected[name], actual[name]
        prefixed = lambda items: {f"{name}.{key}": value for key, value in items.items()}  # noqa: E731
        for key in names("列", prefixed(left.columns), prefixed(right.columns)):
            column = key.split(".", 1)[1]
            differ(key, _describe(left.columns[column]), _describe(right.columns[column]))
        differ(f"{name} の主キー", ", ".join(left.primary_key), ", ".join(right.primary_key))
        for key in names("索引", prefixed(left.indexes), prefixed(right.indexes)):
            index = key.split(".", 1)[1]
            show = lambda value: ("UNIQUE " if value[0] else "") + ", ".join(value[1])  # noqa: E731
            differ(f"索引 {key}", show(left.indexes[index]), show(right.indexes[index]))
    return issues


def check_entity_doc(path: Path, text: str, entities: dict[str, Entity]) -> list[Issue]:
    """見出し(### SampleTable)の下にある「カラム | 型」の表が、エンティティのプロパティと一致することを検査する。"""
    issues: list[Issue] = []
    count = 0
    for section in re.split(r"^#{2,} ", text, flags=re.M)[1:]:
        name = section.splitlines()[0].strip()
        for header, rows in extract_tables(section):
            if header[:2] != ["カラム", "型"]:
                continue
            count += 1
            if name not in entities:
                issues.append(Issue(path, f"列の表の見出しがエンティティではありません: {name}"))
                continue
            documented = {row["カラム"].strip("`"): row["型"].strip("`") for row in rows}
            properties = entities[name].properties
            for prop in properties.keys() - documented.keys():
                issues.append(Issue(path, f"エンティティの列が文書にありません: {name}.{prop}"))
            for prop in documented.keys() - properties.keys():
                issues.append(Issue(path, f"文書の列がエンティティにありません: {name}.{prop}"))
            for prop in properties.keys() & documented.keys():
                if properties[prop] != documented[prop]:
                    issues.append(Issue(path, f"{name}.{prop} の型がエンティティと文書で異なります: {properties[prop]} / {documented[prop]}"))
    if count == 0:
        issues.append(Issue(path, "エンティティの列の表(カラム | 型)がありません"))
    return sorted(issues, key=str)


def check_schema(er_path: Path, ddl_paths: list[Path], models: Path, doc_path: Path) -> tuple[list[Issue], int]:
    er = parse_er(er_path)
    ddls = [parse_ddl(path) for path in ddl_paths]
    ef, entities = parse_ef(models)
    if not er or not ef or not all(ddls):
        raise ParseError("ER・DDL・EF モデルのいずれかから、テーブルを 1 つも読み取れません")
    issues = [issue for path, ddl in zip(ddl_paths, ddls) for issue in compare(er, "ER ", ddl, " DDL ", path)]
    issues += compare(ddls[0], "DDL ", ef, " EF モデル", models)
    issues += check_entity_doc(doc_path, doc_path.read_text(encoding="utf-8"), entities)
    return issues, len(er)
