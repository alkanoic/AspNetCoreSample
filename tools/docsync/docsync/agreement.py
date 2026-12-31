"""塊の設計書から、顧客と業務ルールを合意するための文書を生成する。

front matter に agreement を書いた塊だけを対象にする。業務の節だけを抜き出し、
エラーコードは画面のメッセージに、操作 ID は操作名に、判定表の記号は言葉に置き換える。
技術の話が業務の節に混ざっていれば、顧客に見せる前に気づけるようエラーにする。
"""

from __future__ import annotations

from pathlib import Path
import re

from .definitions import ALL_EMPLOYEES_HEADERS, ERROR_HEADERS, POLICY_HEADERS, STATE_HEADERS, parse_error_definitions
from .openitems import OPEN_ID, STATUS_OPEN, expand_operations, parse_open_items
from .parser import DT_DEFINITION, ERROR_CODE, OPERATION_ID, AggregateDoc, parse_markdown_table

# 判定表の読み方。1 行だけが当てはまることは、check が条件の漏れと重複の検査で保証する
TABLE_GUIDE = "名前が「DT-」で始まる表は、条件と結果の対応を表す判定表です。1 行が 1 つの決まりで、どの場合も当てはまる行は 1 つだけです。「問わない」は、その条件が結果に影響しないことを表します。"
STATUSES = {"draft": "確認前（まだ合意していません）"}
RULE_SECTION = "業務ルール"
# 顧客に見せる節と、確認用の文書での見出し
SECTIONS = {"目的": "目的", "用語": "用語", "関係する業務": "関係する業務", "状態遷移": "状態の流れ", "権限": "操作できる人", "不変条件": "常に守る条件"}
REQUIRED_SECTIONS = ("目的", "用語", "状態遷移", "権限")
# 確認用の文書に出さない節。どちらにもない節は、見せ忘れに気づけるようエラーにする
HIDDEN_SECTIONS = ("構成一覧", "値の集合", "実装への注記", "未確定事項", "操作", "関連文書")
HIDDEN_COLUMNS = {"識別子", "DB 保存値", "ポリシー"}
RESULT_HEADER = "結果"
CODE_HEADER = "エラーコード"
LINK = re.compile(r"\[([^\]]+)\]\([^)]+\)")
# 「条件 → WRK-E001、WRK-E003」の書き方
ERROR_ARROW = re.compile(rf"\s*→\s*({ERROR_CODE.pattern}(?:、{ERROR_CODE.pattern})*)\s*$")
MERMAID_LABEL = re.compile(rf"(:\s*){OPERATION_ID.pattern}\s+")
# ASCII を指定するのは、「HTTPの」のように日本語が続く語も、語の切れ目とみなすため
TECHNICAL = re.compile(r"`|\bHTTP\b|\b(?:INSERT|UPDATE|DELETE|SELECT|NULL)\b|テーブル|ポリシー|楽観排他|悲観排他|定数", re.ASCII)


def output_path(aggregate: AggregateDoc, docs_root: Path) -> Path:
    return docs_root / "agreements" / aggregate.path.name.replace("AGG-", "AGR-", 1)


def _top_sections(text: str) -> dict[str, str]:
    parts = re.split(r"^## (.+?)[ \t]*$", text, flags=re.M)[1:]
    return {title: body.strip("\n") for title, body in zip(parts[::2], parts[1::2])}


def _table(headers: list[str], rows: list[list[str]]) -> list[str]:
    return [f"| {' | '.join(headers)} |", f"|{'---|' * len(headers)}", *(f"| {' | '.join(row)} |" for row in rows)]


class _Renderer:
    def __init__(self, aggregate: AggregateDoc, operation_names: dict[str, str], messages: dict[str, str]) -> None:
        self.aggregate = aggregate
        self.operation_names = operation_names
        self.messages = messages
        self.issues: list[str] = []

    def replace_ids(self, text: str) -> str:
        text = LINK.sub(r"\1", text)
        # 「と」が続くとエラーコードの語の境目が分からなくなるため、間に空白を置いてメッセージに置き換える
        text = ERROR_ARROW.sub(r"。\1 と表示する", text)
        text = ERROR_CODE.sub(lambda m: f"「{self.messages.get(m.group(0), m.group(0))}」", text).replace("」 と表示する", "」と表示する")
        return OPERATION_ID.sub(lambda m: self.operation_names.get(m.group(0), m.group(0)), text)

    def render_table(self, lines: list[str], is_decision: bool) -> list[str]:
        headers, rows = parse_markdown_table(lines)
        if headers == ERROR_HEADERS:
            return []  # メッセージは、判定表と本文のエラーコードの位置に書く
        result = headers.index(RESULT_HEADER) if RESULT_HEADER in headers else len(headers) - 1
        columns = [i for i, header in enumerate(headers) if header not in HIDDEN_COLUMNS]

        def cell(i: int, value: str) -> str:
            if headers[i] == CODE_HEADER:
                return self.messages.get(value, "") if value != "-" else ""
            if is_decision and i < result:
                return {"Y": "はい", "N": "いいえ", "-": "問わない"}.get(value, value)
            return self.replace_ids(value)

        titles = {CODE_HEADER: "表示するメッセージ", "対象操作": "操作", "ロール": "役割"}
        if headers == STATE_HEADERS:
            return []  # 状態の意味は用語の表に書く
        if headers in (POLICY_HEADERS, ALL_EMPLOYEES_HEADERS):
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


def render_agreement(aggregate: AggregateDoc, aggregates: list[AggregateDoc]) -> tuple[str, list[str]]:
    """合意用の文書と、問題のメッセージを返す。"""
    # ほかの塊の操作は、同じ名前の操作と区別できるように塊の名前を付ける
    names = {op.id: op.name if a.id == aggregate.id else f"{a.meta.get('name', a.id)}の{op.name}" for a in aggregates for op in a.operations.values()}
    messages = {e.code: e.message for a in aggregates for e in parse_error_definitions(a.text)}
    renderer = _Renderer(aggregate, names, messages)
    status = STATUSES.get(aggregate.meta["agreement"])
    if status is None:
        renderer.issues.append(f"front matter の agreement は {'/'.join(STATUSES)} のどれかです: {aggregate.meta['agreement']}")
    name = aggregate.meta.get("name", aggregate.id)
    header = [
        f"# {name}の業務ルール（確認用）",
        "",
        "<!-- docsync expand が設計書から生成した文書です。直接編集しないでください -->",
        "",
        f"{name}について、システムが従う業務の決まりをまとめています。実際の業務と合っているかを確認してください。",
        "",
        f"- 状態: {status}",
        f"- 元の設計書: {aggregate.id}",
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
    if items:
        rows = [[i.id, i.content, "・".join(names.get(op, op) for op in sorted(set(expand_operations(i.operations))))] for i in items]
        header += ["", "## 決めていただきたいこと", "", *_table(["番号", "内容", "関係する操作"], rows)]
    return _space_lists("\n".join(header + output)) + "\n", renderer.issues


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
            files[path], messages = render_agreement(aggregate, aggregates)
            issues.extend((aggregate.path, message) for message in messages)
    for path in sorted((docs_root / "agreements").glob("*.md")):
        if path not in files:
            issues.append((path, "元の設計書がありません。設計書に agreement を書くか、この文書を削除してください"))
    return files, issues
