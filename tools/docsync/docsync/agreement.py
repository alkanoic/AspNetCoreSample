"""塊の設計書から、顧客と業務ルールを合意するための文書を生成する。

front matter に agreement を書いた塊だけを対象にする。業務の節だけを抜き出し、
エラーコードは画面のメッセージに、操作 ID は操作名に、ロールは業務上の名前に、判定表の記号は言葉に置き換える。
技術の話が業務の節に混ざっていれば、顧客に見せる前に気づけるようエラーにする。

合意の経緯(日付・出席者・議事録)は外部で管理し、ここでは持たない。front matter の agreement には、
合意した内容の版だけを書く。今の内容の版と比べて、合意済みか、再合意が必要かを決める。
"""

from __future__ import annotations

from dataclasses import dataclass
import hashlib
from pathlib import Path
import re

from .definitions import ALL_EMPLOYEES_HEADERS, ERROR_HEADERS, POLICY_HEADERS, STATE_HEADERS, parse_error_definitions, parse_role_names
from .openitems import OPEN_ID, STATUS_OPEN, expand_operations, parse_open_items
from .parser import DT_DEFINITION, ERROR_CODE, OPERATION_ID, AggregateDoc, parse_markdown_table

# 判定表の読み方。1 行だけが当てはまることは、check が条件の漏れと重複の検査で保証する
TABLE_GUIDE = "名前が「DT-」で始まる表は、条件と結果の対応を表す判定表です。1 行が 1 つの決まりで、どの場合も当てはまる行は 1 つだけです。「問わない」は、その条件が結果に影響しないことを表します。"
NOT_AGREED = "draft"
VERSION = re.compile(r"v[0-9a-f]{8}")
RULE_SECTION = "業務ルール"
# 顧客に見せる節と、確認用の文書での見出し
SECTIONS = {"目的": "目的", "用語": "用語", "関係する業務": "関係する業務", "状態遷移": "状態の流れ", "権限": "操作できる人", "不変条件": "常に守る条件"}
REQUIRED_SECTIONS = ("目的", "用語", "状態遷移", "権限")
# 確認用の文書に出さない節。どちらにもない節は、見せ忘れに気づけるようエラーにする
HIDDEN_SECTIONS = ("構成一覧", "値の集合", "実装への注記", "未確定事項", "操作", "関連文書")
HIDDEN_COLUMNS = {"識別子", "DB 保存値", "ポリシー"}
RESULT_HEADER = "結果"
CODE_HEADER = "エラーコード"
EXAMPLE_ID = re.compile(r"^\*\*EX-[A-Z0-9]+-\d+ 具体例\*\*")
LINK = re.compile(r"\[([^\]]+)\]\([^)]+\)")
# 「条件 → WRK-E001、WRK-E003」の書き方
ERROR_ARROW = re.compile(rf"\s*→\s*({ERROR_CODE.pattern}(?:、{ERROR_CODE.pattern})*)\s*$")
MERMAID_LABEL = re.compile(rf"(:\s*){OPERATION_ID.pattern}\s+")
# ASCII を指定するのは、「HTTPの」のように日本語が続く語も、語の切れ目とみなすため
TECHNICAL = re.compile(r"`|\bHTTP\b|\b(?:INSERT|UPDATE|DELETE|SELECT|NULL)\b|テーブル|ポリシー|楽観排他|悲観排他|定数", re.ASCII)


@dataclass
class Agreement:
    """合意用の文書。agreed は合意した内容の版で、まだ合意していなければ None。"""

    text: str
    version: str
    agreed: str | None
    issues: list[str]

    @property
    def state(self) -> str:
        if self.agreed is None:
            return "draft"
        return "agreed" if self.agreed == self.version else "changed"


def content_version(content: str) -> str:
    """顧客に見せる内容から版を計算する。読み方の説明は業務の決まりではないため、版に含めない。"""
    return "v" + hashlib.sha256(content.replace(TABLE_GUIDE, "").strip().encode()).hexdigest()[:8]


def _status_lines(version: str, agreed: str | None, has_open_items: bool) -> list[str]:
    if agreed is None:
        status = "確認前（まだ合意していません）"
    elif agreed != version:
        status = f"再合意が必要（合意した版 {agreed} から、内容が変わった）"
    else:
        status = "合意済み（「決めていただきたいこと」を除く）" if has_open_items else "合意済み"
    return [f"- 状態: {status}", f"- 内容の版: {version}"]


def output_path(aggregate: AggregateDoc, docs_root: Path) -> Path:
    return docs_root / "agreements" / aggregate.path.name.replace("AGG-", "AGR-", 1)


def _top_sections(text: str) -> dict[str, str]:
    parts = re.split(r"^## (.+?)[ \t]*$", text, flags=re.M)[1:]
    return {title: body.strip("\n") for title, body in zip(parts[::2], parts[1::2])}


def _table(headers: list[str], rows: list[list[str]]) -> list[str]:
    return [f"| {' | '.join(headers)} |", f"|{'---|' * len(headers)}", *(f"| {' | '.join(row)} |" for row in rows)]


class _Renderer:
    def __init__(self, aggregate: AggregateDoc, operation_names: dict[str, str], messages: dict[str, str], role_names: dict[str, str]) -> None:
        self.aggregate = aggregate
        self.operation_names = operation_names
        self.messages = messages
        self.role_names = role_names
        self.issues: list[str] = []

    def replace_ids(self, text: str) -> str:
        text = LINK.sub(r"\1", text)
        # 「と」が続くとエラーコードの語の境目が分からなくなるため、間に空白を置いてメッセージに置き換える
        text = ERROR_ARROW.sub(r"。\1 と表示する", text)
        text = ERROR_CODE.sub(lambda m: f"「{self.messages.get(m.group(0), m.group(0))}」", text).replace("」 と表示する", "」と表示する")
        return OPERATION_ID.sub(lambda m: self.operation_names.get(m.group(0), m.group(0)), text)

    def role_name(self, role: str) -> str:
        if role not in self.role_names:
            self.issues.append(f"ロールの業務上の名前がありません。index.md の「役割」の表に追加してください: {role}")
        return self.role_names.get(role, role)

    def render_table(self, lines: list[str], is_decision: bool) -> list[str]:
        headers, rows = parse_markdown_table(lines)
        if headers == ERROR_HEADERS:
            return []  # メッセージは、判定表と本文のエラーコードの位置に書く
        result = headers.index(RESULT_HEADER) if RESULT_HEADER in headers else len(headers) - 1
        is_policy = headers in (POLICY_HEADERS, ALL_EMPLOYEES_HEADERS)
        columns = [i for i, header in enumerate(headers) if header not in HIDDEN_COLUMNS]

        def cell(i: int, value: str) -> str:
            if headers[i] == CODE_HEADER:
                return self.messages.get(value, "") if value != "-" else ""
            if is_policy and headers[i] == "ロール":
                return ", ".join(self.role_name(role.strip().strip("`")) for role in value.split(","))
            if is_decision and i < result:
                return {"Y": "はい", "N": "いいえ", "-": "問わない"}.get(value, value)
            return self.replace_ids(value)

        titles = {CODE_HEADER: "表示するメッセージ", "対象操作": "操作", "ロール": "役割"}
        if headers == STATE_HEADERS:
            return []  # 状態の意味は用語の表に書く
        if is_policy:
            columns = [2, headers.index("ロール")]
        return _table([titles.get(headers[i], headers[i]) for i in columns], [[cell(i, row[headers[i]]) for i in columns] for row in rows])

    def render(self, where: str, text: str) -> str:
        output: list[str] = []
        lines = text.splitlines()
        index = 0
        is_decision = in_code = False
        while index < len(lines):
            line = lines[index]
            if line.startswith("|") and not in_code:
                end = next((i for i in range(index, len(lines)) if not lines[i].startswith("|")), len(lines))
                output.extend(self.render_table(lines[index:end], is_decision))
                index = end
                is_decision = False
                continue
            if line.startswith("```"):
                in_code = not in_code
                output.append(line)
            elif in_code:
                output.append(MERMAID_LABEL.sub(r"\1", line))
            else:
                line = EXAMPLE_ID.sub("**具体例**", line)  # ID はテストとの照合に使うもので、顧客には見せない
                is_decision = bool(DT_DEFINITION.match(line)) or (is_decision and not line.strip())
                # エラーの表の見出し。表を出さないため、見出しも出さない
                if not re.match(r"- (?:追加)?エラーコードとメッセージ\s*$", line):
                    output.append(self.replace_ids(line))
            index += 1
        rendered = re.sub(r"\n{3,}", "\n\n", "\n".join(output)).strip("\n")
        prose = re.sub(r"```.*?```", "", rendered, flags=re.S)
        tables = "|".join(re.escape(table) for table in sorted(self.aggregate.composition_tables))
        for word in sorted({m.group(0) for m in TECHNICAL.finditer(prose)} | set(re.findall(rf"\b(?:{tables})\b", prose, re.I | re.ASCII) if tables else ())):
            self.issues.append(f"業務の節に技術の用語があります。「実装への注記」に移してください: {where} {word}")
        return rendered


def _role_names(aggregate: AggregateDoc) -> tuple[dict[str, str], list[str]]:
    """ロールの業務上の名前と、問題のメッセージを返す。名前は塊をまたいで同じため、設計書の index.md に書く。"""
    index = aggregate.path.parents[2] / "index.md"
    pairs = parse_role_names(index.read_text(encoding="utf-8")) if index.is_file() else []
    issues = [
        f"index.md の「役割」の表で、{title}が重複しています: {value}"
        for title, values in (("ロール", [role for role, _ in pairs]), ("役割", [name for _, name in pairs]))
        for value in sorted({v for v in values if values.count(v) > 1})
    ]
    return dict(pairs), issues


def render_agreement(aggregate: AggregateDoc, aggregates: list[AggregateDoc]) -> Agreement:
    """合意用の文書を作る。問題のメッセージは issues に入れる。"""
    # ほかの塊の操作は、同じ名前の操作と区別できるように塊の名前を付ける
    names = {op.id: op.name if a.id == aggregate.id else f"{a.meta.get('name', a.id)}の{op.name}" for a in aggregates for op in a.operations.values()}
    messages = {e.code: e.message for a in aggregates for e in parse_error_definitions(a.text)}
    role_names, role_issues = _role_names(aggregate)
    renderer = _Renderer(aggregate, names, messages, role_names)
    renderer.issues += role_issues
    agreed = None if aggregate.meta["agreement"] == NOT_AGREED else aggregate.meta["agreement"]
    if agreed is not None and not VERSION.fullmatch(agreed):
        renderer.issues.append(f"front matter の agreement は {NOT_AGREED} か、合意した内容の版(例: v0123abcd)です: {agreed}")
    name = aggregate.meta.get("name", aggregate.id)
    header = [
        f"# {name}の業務ルール（確認用）",
        "",
        "<!-- docsync expand が設計書から生成した文書です。直接編集しないでください -->",
        "",
        f"{name}について、システムが従う業務の決まりをまとめています。実際の業務と合っているかを確認してください。合意したら、議事録に「内容の版」の番号を書いてください。内容が変わると、この番号も変わります。",
        "",
    ]
    output: list[str] = []
    sections = _top_sections(aggregate.text)
    for title in sections:
        if title not in SECTIONS and title not in HIDDEN_SECTIONS:
            renderer.issues.append(f"合意用の文書に出すかどうかが決まっていない節です: ## {title}")
    for title, heading in SECTIONS.items():
        if title in sections:
            output += ["", f"## {heading}", "", renderer.render(title, sections[title])]
        elif title in REQUIRED_SECTIONS:
            renderer.issues.append(f"合意用の文書に必要な節がありません: ## {title}")
    output += ["", "## 操作ごとの決まり", "", TABLE_GUIDE]
    for operation in aggregate.operations.values():
        rule = operation.sections.get(RULE_SECTION)
        if not rule:
            renderer.issues.append(f"合意用の文書に必要な節がありません: {operation.id} #### {RULE_SECTION}")
            continue
        output += ["", f"### {operation.name}", "", renderer.render(operation.id, rule)]
        # 定義したメッセージが、表を省いたことで抜け落ちないようにする
        shown = "\n".join(output)
        for error in parse_error_definitions(rule):
            if error.message not in shown:
                renderer.issues.append(f"エラーになる条件が業務ルールに書かれていません: {operation.id} {error.code}")
    # ほかの塊の未確定事項でも、本文で触れていれば載せる
    referenced = set(OPEN_ID.findall("\n".join(output)))
    items = [
        item
        for a in aggregates
        for item in parse_open_items(a.text)[0]
        if item.status == STATUS_OPEN and (a.id == aggregate.id or item.id in referenced)
    ]
    questions: list[str] = []
    if items:
        rows = [[i.id, i.content, "・".join(names.get(op, op) for op in sorted(set(expand_operations(i.operations))))] for i in items]
        questions = ["", "## 決めていただきたいこと", "", *_table(["番号", "内容", "関係する操作"], rows)]
    version = content_version("\n".join(questions + output))
    header += [*_status_lines(version, agreed, bool(items)), f"- 元の設計書: {aggregate.id}"]
    return Agreement(_space_lists("\n".join(header + questions + output)) + "\n", version, agreed, renderer.issues)


def _space_lists(text: str) -> str:
    """表や段落の直後の箇条書きが続きとみなされないよう、間に空行を入れる。"""
    lines: list[str] = []
    for line in text.splitlines():
        if line.startswith("- ") and lines and lines[-1].strip() and not lines[-1].startswith("- "):
            lines.append("")
        lines.append(line)
    return "\n".join(lines)


def agreement_files(aggregates: list[AggregateDoc], docs_root: Path) -> tuple[dict[Path, str], list[tuple[Path, str]]]:
    """生成するファイルと、(設計書のパス, 問題のメッセージ)を返す。"""
    files: dict[Path, str] = {}
    issues: list[tuple[Path, str]] = []
    for aggregate in aggregates:
        if "agreement" in aggregate.meta:
            path = output_path(aggregate, docs_root)
            agreement = render_agreement(aggregate, aggregates)
            files[path] = agreement.text
            issues.extend((aggregate.path, message) for message in agreement.issues)
    for path in sorted((docs_root / "agreements").glob("*.md")):
        if path not in files:
            issues.append((path, "元の設計書がありません。設計書に agreement を書くか、この文書を削除してください"))
    return files, issues


def count_states(aggregates: list[AggregateDoc]) -> dict[str, int]:
    """合意の状態(draft / agreed / changed)ごとの塊の数を返す。"""
    states = [render_agreement(a, aggregates).state for a in aggregates if "agreement" in a.meta]
    return {state: states.count(state) for state in ("draft", "agreed", "changed")}


def record_agreement(aggregates: list[AggregateDoc], aggregate_id: str, version: str) -> tuple[Path, str]:
    """合意した内容の版を front matter に書いた、設計書のパスと本文を返す。

    顧客が見た版を指定させ、今の内容と違えば記録しない。確認の後に変わった内容を、合意済みにしないため。
    """
    aggregate = next((a for a in aggregates if a.id == aggregate_id and "agreement" in a.meta), None)
    if aggregate is None:
        raise ValueError(f"front matter に agreement がある設計書が見つかりません: {aggregate_id}")
    agreement = render_agreement(aggregate, aggregates)
    if agreement.issues:
        raise ValueError("合意用の文書に問題があります: " + " / ".join(agreement.issues))
    if agreement.version != version:
        raise ValueError(f"合意した版 {version} は、今の内容の版 {agreement.version} と違います。合意した後に内容が変わっているため、記録できません")
    return aggregate.path, re.sub(r"^agreement:.*$", f"agreement: {version}", aggregate.text, count=1, flags=re.M)
