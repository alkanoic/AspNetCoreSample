"""OpenAPI 定義(swagger.json)から文書の API 一覧を生成し、文書に書かれた API のパスを照合する。

文書のマーカーの間を、API の表で置き換える。
    <!-- api-list:begin -->          全 API(タグごとの見出しつき)
    <!-- api-list:begin Token -->    指定したタグの API だけ
    <!-- api-list:end -->
"""

from __future__ import annotations

from dataclasses import dataclass
import json
from pathlib import Path
import re

from .checks import Issue

METHODS = ("get", "post", "put", "patch", "delete")
BEGIN = re.compile(r"^<!-- api-list:begin(?: (\S+))? -->$")
END = "<!-- api-list:end -->"
# 文書中の API のパス。前に HTTP メソッドがあれば、メソッドも照合する。../api/overview.md のような相対リンクは除く
DOC_API_PATH = re.compile(r"(?:\b(GET|POST|PUT|PATCH|DELETE)\s+)?(?<![\w./])(/api/[A-Za-z0-9_{][\w\-/{}*]*)")


@dataclass(frozen=True)
class ApiOperation:
    method: str
    path: str
    tag: str
    summary: str
    authenticated: bool
    policies: tuple[str, ...]


def load_operations(openapi: Path) -> list[ApiOperation]:
    document = json.loads(openapi.read_text(encoding="utf-8-sig"))
    operations: list[ApiOperation] = []
    for path, item in document["paths"].items():
        for method in METHODS:
            if method not in item:
                continue
            operation = item[method]
            requirements = operation.get("security") or []
            policies = {scope for requirement in requirements for scopes in requirement.values() for scope in scopes}
            operations.append(
                ApiOperation(
                    method.upper(),
                    path,
                    (operation.get("tags") or ["(タグなし)"])[0],
                    " ".join(operation.get("summary", "").split()),
                    bool(requirements),
                    tuple(sorted(policies)),
                )
            )
    return operations


def _auth_label(operation: ApiOperation) -> str:
    if not operation.authenticated:
        return "不要"
    if operation.policies:
        return "要（ポリシー " + "、".join(f"`{p}`" for p in operation.policies) + "）"
    return "要"


def _render_table(operations: list[ApiOperation]) -> list[str]:
    lines = ["| メソッド | パス | 概要 | 認証 |", "| -------- | ---- | ---- | ---- |"]
    for op in operations:
        summary = op.summary.replace("|", "\\|")
        lines.append(f"| {op.method} | `{op.path}` | {summary} | {_auth_label(op)} |")
    return lines


def render_list(operations: list[ApiOperation], tag: str | None) -> list[str]:
    if tag is not None:
        return ["", *_render_table([op for op in operations if op.tag == tag]), ""]
    lines = [""]
    for name in dict.fromkeys(op.tag for op in operations):
        lines += [f"### {name}", "", *_render_table([op for op in operations if op.tag == name]), ""]
    return lines


def expand_api_lists(path: Path, text: str, operations: list[ApiOperation]) -> tuple[str, list[Issue], list[str | None]]:
    """マーカーの間を置き換えたテキスト、問題、展開したタグ(全 API は None)を返す。"""
    tags = {op.tag for op in operations}
    lines = text.splitlines()
    output: list[str] = []
    issues: list[Issue] = []
    expanded: list[str | None] = []
    index = 0
    while index < len(lines):
        output.append(lines[index])
        match = BEGIN.match(lines[index])
        index += 1
        if not match:
            continue
        end = next((i for i in range(index, len(lines)) if lines[i] == END), None)
        if end is None:
            issues.append(Issue(path, "api-list マーカーの終わりがありません"))
            continue
        tag = match.group(1)
        if tag is not None and tag not in tags:
            issues.append(Issue(path, f"api-list マーカーのタグが OpenAPI 定義にありません: {tag}"))
            continue
        output += [*render_list(operations, tag), END]
        expanded.append(tag)
        index = end + 1
    return "\n".join(output) + ("\n" if text.endswith("\n") else ""), issues, expanded


def check_api_paths(path: Path, text: str, operations: list[ApiOperation]) -> list[Issue]:
    """文書に書かれた API のパスが実在することを検査する。

    メソッドつきは、メソッドとパスの完全一致。パスだけの場合は、ベースパス(`/api/Token` や `/api/Token/*`)も認める。
    """
    exact = {(op.method, op.path) for op in operations}
    paths = {op.path for op in operations}
    issues: list[Issue] = []
    for number, line in enumerate(text.splitlines(), 1):
        for method, api_path in DOC_API_PATH.findall(line):
            if method:
                found = (method, api_path.rstrip("/")) in exact
            else:
                base = api_path.rstrip("*").rstrip("/")
                found = any(p == base or p.startswith(base + "/") for p in paths)
            if not found:
                issues.append(Issue(path, f"{number} 行目の API が OpenAPI 定義にありません: {method} {api_path}".replace(":  ", ": ")))
    return issues
