"""画面設計書の「画面項目」の表と、画面の実装(.vue)・OpenAPI 定義を照合する。

設計書には、実装のファイルごとに見出しと表を書く(パスは --screen-root からの相対)。
    ## 画面項目
    ### 新規(`pages/work-schedules/new.vue`)
    | 画面項目 | 種類 | 対応 | 備考 |
    |---|---|---|---|
    | 勤務日 | 入力 | `workDate` | |
    | 登録 | ボタン | OP-WRK-001 | |
複数の画面が使う部品(components/)の表は、どれか 1 つの画面設計書にだけ書く。

種類は、画面の要素と次のように対応する。
    入力   <UFormField label="...">、<label>、<legend>、class="label" の要素、<th>(行を編集する表)
    表示   <th>、<dt>
    ボタン <UButton>、<button>
    リンク <UButton to="...">、<NuxtLink>、<a>(文言が固定のものだけ)
"""

from __future__ import annotations

from collections import Counter
from dataclasses import dataclass, field
from html.parser import HTMLParser
import json
from pathlib import Path
import re

from .checks import SCREEN_ID, SCREEN_SOURCE_EXCLUDED_DIRS, Issue
from .parser import OPERATION_ID, ScreenDoc, parse_markdown_table

SECTION = "## 画面項目"
FILE_HEADING = re.compile(r"^### .*\(`([^`]+\.vue)`\)\s*$")
HEADERS = ["画面項目", "種類", "対応", "備考"]
INPUT, DISPLAY, BUTTON, LINK = KINDS = ("入力", "表示", "ボタン", "リンク")
TAG_KINDS = {
    "label": (INPUT,),
    "legend": (INPUT,),
    "th": (DISPLAY, INPUT),
    "dt": (DISPLAY,),
    "button": (BUTTON,),
    "ubutton": (BUTTON,),
    "nuxtlink": (LINK,),
    "routerlink": (LINK,),
    "a": (LINK,),
}
API_ITEM = re.compile(r"^`([A-Za-z]\w*)`$")
TEMPLATE = re.compile(r"<template\b[^>]*>.*</template>", re.DOTALL)
INTERPOLATION = re.compile(r"\{\{(.*?)\}\}", re.DOTALL)
STRING_LITERAL = re.compile(r"'[^']*'|\"[^\"]*\"")


@dataclass(frozen=True)
class Field:
    line: int
    name: str
    kind: str
    target: str


@dataclass(frozen=True)
class Element:
    line: int
    tag: str
    text: str
    kinds: tuple[str, ...]


@dataclass
class VueTemplate:
    elements: list[Element] = field(default_factory=list)
    bound_words: set[str] = field(default_factory=set)
    tags: set[str] = field(default_factory=set)


class _TemplateParser(HTMLParser):
    def __init__(self, first_line: int) -> None:
        super().__init__()
        self.result = VueTemplate()
        self._first_line = first_line
        self._open: list[tuple[str, int, tuple[str, ...], list[str]]] = []

    def _bind(self, expression: str) -> None:
        self.result.bound_words.update(re.findall(r"\w+", STRING_LITERAL.sub("", expression)))

    def _visit(self, tag: str, attrs: list[tuple[str, str | None]]) -> tuple[str, ...] | None:
        self.result.tags.add(tag.replace("-", ""))
        for name, value in attrs:
            if value and name.startswith((":", "@", "#", "v-")):
                self._bind(value)
        if "label" in (dict(attrs).get("class") or "").split():
            return (INPUT,)
        name = tag.replace("-", "")
        attributes = dict(attrs)
        kinds = (LINK,) if name == "ubutton" and ("to" in attributes or ":to" in attributes) else TAG_KINDS.get(name)
        # Nuxt UI の部品は、文言を label 属性でも書ける
        if name in ("uformfield", "ubutton") and (label := attributes.get("label") or ("{{}}" if ":label" in attributes else "")):
            line = self._first_line + self.getpos()[0] - 1
            self.result.elements.append(Element(line, tag, label, kinds or (INPUT,)))
        return kinds

    def handle_starttag(self, tag: str, attrs: list[tuple[str, str | None]]) -> None:
        if kinds := self._visit(tag, attrs):
            self._open.append((tag, self._first_line + self.getpos()[0] - 1, kinds, []))

    def handle_startendtag(self, tag: str, attrs: list[tuple[str, str | None]]) -> None:
        self._visit(tag, attrs)

    def handle_data(self, data: str) -> None:
        for *_, texts in self._open:
            texts.append(data)

    def handle_endtag(self, tag: str) -> None:
        if self._open and self._open[-1][0] == tag:
            _, line, kinds, texts = self._open.pop()
            if text := " ".join("".join(texts).split()):
                self.result.elements.append(Element(line, tag, text, kinds))


def parse_vue(text: str) -> VueTemplate:
    match = TEMPLATE.search(text)
    if match is None:
        return VueTemplate()
    parser = _TemplateParser(text.count("\n", 0, match.start()) + 1)
    # {{ a < b }} の < をタグと読み違えないように、式は先に取り出して同じ行数の印に置き換える
    expressions: list[str] = []

    def mask(found: re.Match[str]) -> str:
        expressions.append(found.group(1))
        return "{{" + "\n" * found.group(0).count("\n") + "}}"

    parser.feed(INTERPOLATION.sub(mask, re.sub(r"<!--.*?-->", lambda m: "\n" * m.group(0).count("\n"), match.group(0), flags=re.DOTALL)))
    parser.close()
    for expression in expressions:
        parser._bind(expression)
    return parser.result


def section_text(screen: ScreenDoc) -> str:
    """「画面項目」の節の本文。"""
    _, _, rest = f"\n{screen.text}".partition(f"\n{SECTION}\n")
    return re.split(r"^## ", rest, maxsplit=1, flags=re.MULTILINE)[0]


def parse_fields(screen: ScreenDoc) -> tuple[dict[str, list[Field]], list[Issue]]:
    """「画面項目」の節を、実装のファイル → 項目で返す。"""
    files: dict[str, list[Field]] = {}
    issues: list[Issue] = []
    inside = False
    current: str | None = None
    lines = screen.text.splitlines()
    index = 0
    while index < len(lines):
        line = lines[index]
        index += 1
        if line.startswith(("# ", "## ")):
            inside, current = line.strip() == SECTION, None
        elif inside and line.startswith("### "):
            match = FILE_HEADING.match(line)
            current = match.group(1) if match else None
            if current is None:
                issues.append(Issue(screen.path, f"{index} 行目の見出しに実装のファイルがありません(### 名前(`pages/xxx.vue`) の形で書いてください)"))
            elif current in files:
                issues.append(Issue(screen.path, f"画面項目の実装のファイルが重複しています: {current}"))
            else:
                files[current] = []
        elif inside and line.startswith("|"):
            start = index
            while index < len(lines) and lines[index].startswith("|"):
                index += 1
            headers, _ = parse_markdown_table(lines[start - 1 : index])
            if headers != HEADERS:
                issues.append(Issue(screen.path, f"{start} 行目の画面項目の表の列が違います({' | '.join(HEADERS)} にしてください)"))
                continue
            if current is None:
                issues.append(Issue(screen.path, f"{start} 行目の画面項目の表は、実装のファイルの見出しの下に書いてください"))
                continue
            for number in range(start + 2, index + 1):
                cells = [cell.strip() for cell in lines[number - 1].strip().strip("|").split("|")]
                if len(cells) != len(HEADERS) or cells[1] not in KINDS:
                    issues.append(Issue(screen.path, f"{number} 行目の画面項目を読み取れません(種類は {'・'.join(KINDS)} のどれかにしてください)"))
                else:
                    files[current].append(Field(number, cells[0], cells[1], cells[2]))
    return files, issues


def _schema_names(document: dict, schema: object, seen: set[str]) -> set[str]:
    """スキーマの項目名を、参照先と入れ子も含めて集める。"""
    names: set[str] = set()
    if isinstance(schema, list):
        for item in schema:
            names |= _schema_names(document, item, seen)
    elif isinstance(schema, dict):
        reference = schema.get("$ref")
        if isinstance(reference, str) and reference not in seen:
            seen.add(reference)
            names |= _schema_names(document, document["components"]["schemas"][reference.rsplit("/", 1)[-1]], seen)
        for name, child in (schema.get("properties") or {}).items():
            names |= {name} | _schema_names(document, child, seen)
        for key in ("items", "allOf", "oneOf", "anyOf"):
            names |= _schema_names(document, schema.get(key), seen)
    return names


def load_api_items(openapi: Path) -> dict[str, dict[str, set[str]]]:
    """操作 ID → 種類(入力・表示)→ API の項目名。操作 ID は API の概要(summary)から読む。"""
    document = json.loads(openapi.read_text(encoding="utf-8-sig"))
    result: dict[str, dict[str, set[str]]] = {}
    for item in document["paths"].values():
        for operation in item.values():
            match = OPERATION_ID.match(operation.get("summary", "")) if isinstance(operation, dict) else None
            if match is None:
                continue
            # クエリの名前は C# のプロパティ名(From)で出力されるが、画面では from と書く。大文字と小文字は区別されない
            inputs = {p["name"][:1].lower() + p["name"][1:] for p in operation.get("parameters", []) if p["in"] in ("query", "path")}
            for media in operation.get("requestBody", {}).get("content", {}).values():
                inputs |= _schema_names(document, media.get("schema"), set())
            outputs: set[str] = set()
            for status, response in operation.get("responses", {}).items():
                if status.startswith("2"):
                    for media in response.get("content", {}).values():
                        outputs |= _schema_names(document, media.get("schema"), set())
            result[match.group(0)] = {INPUT: inputs, DISPLAY: outputs}
    return result


def _check_target(screen: ScreenDoc, row: Field, bound_words: set[str], api: dict[str, dict[str, set[str]]] | None) -> str | None:
    """「対応」の列の誤りを返す。"""
    if row.target == "-":
        return None
    if row.kind == BUTTON:
        return None if row.target in screen.operations else f"対応は、画面の operations にある操作 ID か - にしてください: {row.target}"
    if row.kind == LINK:
        return None if SCREEN_ID.fullmatch(row.target) else f"対応は、遷移先の画面 ID か - にしてください: {row.target}"
    match = API_ITEM.match(row.target)
    if match is None:
        return f"対応は、API の項目名(バッククォートで囲む)か - にしてください: {row.target}"
    name = match.group(1)
    if api is not None and not any(name in api.get(operation, {}).get(row.kind, ()) for operation in screen.operations):
        return f"画面の操作の API の{'入力' if row.kind == INPUT else '応答'}に項目がありません: {name}"
    if name not in bound_words:
        return f"画面の実装で API の項目を使っていません: {name}"
    return None


def check_screen_fields(screens: list[ScreenDoc], screen_root: Path, openapi: Path | None = None) -> list[Issue]:
    """画面項目の表と、実装の文言・API の項目を照合する。"""
    if not screen_root.is_dir():
        return []  # check_screens_impl が報告する
    sources = {
        path.relative_to(screen_root).as_posix(): path.read_text(encoding="utf-8")
        for path in sorted(screen_root.rglob("*.vue"))
        if not SCREEN_SOURCE_EXCLUDED_DIRS & set(path.relative_to(screen_root).parts)
    }
    api = load_api_items(openapi) if openapi else None
    # components/a/Foo.vue は <Foo> か <AFoo> で使われる
    components: dict[str, str] = {}
    for name in sources:
        if name.startswith("components/"):
            parts = name.removeprefix("components/").removesuffix(".vue").split("/")
            components[parts[-1].lower()] = components["".join(parts).lower()] = name
    issues: list[Issue] = []
    known = {screen.meta.get("id") for screen in screens}
    parsed = [(screen, *parse_fields(screen)) for screen in screens]
    # 部品 → 項目の表を書いた画面設計書と、その表
    shared: dict[str, tuple[ScreenDoc, list[Field]]] = {}
    for screen, files, _ in parsed:
        for name in (name for name in files if name.startswith("components/")):
            if name in shared:
                owner = shared[name][0].meta.get("id")
                issues.append(Issue(screen.path, f"部品の画面項目は 1 か所にだけ書いてください({owner} にあります): {name}"))
            else:
                shared[name] = (screen, files[name])
    for screen, files, field_issues in parsed:
        issues.extend(field_issues)
        for row in (row for rows in files.values() for row in rows if row.kind == LINK):
            if SCREEN_ID.fullmatch(row.target) and row.target not in known:
                issues.append(Issue(screen.path, f"{row.line} 行目の画面項目「{row.name}」: 遷移先の画面設計書がありません: {row.target}"))
        if screen.meta.get("code-status") == "planned":
            continue
        for operation in screen.operations:
            if api is not None and operation not in api:
                issues.append(Issue(screen.path, f"画面の操作の API が OpenAPI 定義にありません: {operation}"))
        used: set[str] = set()
        for name in files:
            if name not in sources:
                issues.append(Issue(screen.path, f"画面項目の実装のファイルがありません: {name}"))
                continue
            template = parse_vue(sources[name])
            used |= _used_components(template, sources, components)
            issues.extend(_check_file(screen, screen_root / name, files[name], template, api))
        for name, text in sources.items():
            if name in files:
                continue
            if name in used and name in shared:
                issues.extend(_check_shared(screen, name, *shared[name], parse_vue(text), api))
            elif screen.meta.get("id") in SCREEN_ID.findall(text) or (name in used and parse_vue(text).elements):
                issues.append(Issue(screen.path, f"画面項目の節に、画面の実装のファイルがありません: {name}"))
    return issues


def _used_components(template: VueTemplate, sources: dict[str, str], components: dict[str, str]) -> set[str]:
    """テンプレートから使う部品。部品の中で使う部品も含む。"""
    used: set[str] = set()
    pending = [template]
    while pending:
        found = {components[tag] for tag in pending.pop().tags if tag in components} - used
        used |= found
        pending.extend(parse_vue(sources[name]) for name in found)
    return used


def _check_shared(
    screen: ScreenDoc, name: str, owner: ScreenDoc, rows: list[Field], template: VueTemplate, api: dict[str, dict[str, set[str]]] | None
) -> list[Issue]:
    """ほかの画面設計書に表がある部品を、この画面の操作の API と照合する。文言は、表を書いた画面の検査で照合する。"""
    owner_id = owner.meta.get("id")
    issues: list[Issue] = []
    # 同じ画面設計書に複数の部品の表があるため、画面 ID だけでなく見出しの名前でも参照を確かめる
    title = re.search(rf"^### (.+?)\(`{re.escape(name)}`\)", section_text(owner), re.MULTILINE)
    reference = f"{owner_id} の「{title.group(1)}」" if title else str(owner_id)
    if reference not in section_text(screen):
        issues.append(Issue(screen.path, f"部品の画面項目は {owner_id} にあります。画面項目の節に {reference} と書いてください: {name}"))
    for row in rows:
        if problem := _check_target(screen, row, template.bound_words, api):
            issues.append(Issue(screen.path, f"{owner_id} に書かれた部品の画面項目「{row.name}」({row.kind})を、この画面で使えません: {problem}"))
    return issues


def _check_file(screen: ScreenDoc, path: Path, rows: list[Field], template: VueTemplate, api: dict[str, dict[str, set[str]]] | None) -> list[Issue]:
    issues: list[Issue] = []
    remaining: list[Element] = []
    for element in template.elements:
        if "{{" not in element.text:
            remaining.append(element)
        elif LINK not in element.kinds:
            issues.append(Issue(path, f"{element.line} 行目の <{element.tag}> の文言が式のため、画面設計書と照合できません(固定の文言にしてください)"))
    duplicated = [key for key, count in Counter((row.name, row.kind) for row in rows).items() if count > 1]
    issues.extend(Issue(screen.path, f"画面項目が重複しています: {name}({kind}) {path.name}") for name, kind in duplicated)
    for row in rows:
        label = f"{row.line} 行目の画面項目「{row.name}」({row.kind})"
        if not any(e.text == row.name and row.kind in e.kinds for e in remaining):
            issues.append(Issue(screen.path, f"{label}が画面の実装にありません: {path.name}"))
        elif problem := _check_target(screen, row, template.bound_words, api):
            issues.append(Issue(screen.path, f"{label}: {problem}"))
    for element in remaining:
        if not any(element.text == row.name and row.kind in element.kinds for row in rows):
            issues.append(
                Issue(path, f"{element.line} 行目の「{element.text}」({'か'.join(element.kinds)})が、画面設計書 {screen.meta.get('id')} の画面項目にありません")
            )
    return issues
