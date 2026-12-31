"""設計書が、画面や API の方式に依存しない書き方になっているかを検査する。

方式を変えても業務ルールを書き直さずに済むように、結果を「権限エラー」のように書く。
方式によって変わることは、画面設計書の「実装」の節と、処理方式の文書に書く。
"""

from __future__ import annotations

import re

# 方式によって変わることを書く節。関連文書は、処理方式の文書の名前と注記を含むため対象にしない
SCREEN_ALLOWED_SECTIONS = frozenset({"実装", "関連文書"})
AGGREGATE_ALLOWED_SECTIONS = frozenset({"関連文書"})

# ASCII を指定するのは、「HTTPの」のように日本語が続く語も、語の切れ目とみなすため。
# 状態コードの数字は、「500 文字」のような量と区別できるように、応答の話だとわかる語が続くときだけ対象にする。
# DELETE は、データ更新仕様の表で使うため対象にしない
METHOD_TERM = re.compile(
    r"\b(?:HTTPS?|(?:Web ?)?API|OpenAPI|REST|JSON|GET|POST|PUT|PATCH|MVC|SPA|Nuxt|Vue|Razor)\b"
    r"|\bWebApi\b|/api/|\bSwagger\b"
    r"|\b[45]\d\d(?= ?(?:を返|で返|で応答|応答|エラー))"
    r"|ステータスコード|エンドポイント|リクエスト|レスポンス|トークン",
    re.ASCII,
)


def find_method_terms(text: str, allowed_sections: frozenset[str]) -> list[tuple[int, str]]:
    """方式の用語を、行番号と語の組で返す。front matter と allowed_sections の節は対象にしない。"""
    found: list[tuple[int, str]] = []
    lines = text.splitlines()
    in_frontmatter = bool(lines) and lines[0].strip() == "---"
    in_code = False
    allowed = False
    for number, line in enumerate(lines, start=1):
        if in_frontmatter:
            in_frontmatter = number == 1 or line.strip() != "---"
            continue
        if line.startswith("```"):
            in_code = not in_code
        elif not in_code and re.match(r"##? ", line):
            allowed = line.lstrip("#").strip() in allowed_sections
        if not allowed:
            found.extend((number, word) for word in dict.fromkeys(METHOD_TERM.findall(line)))
    return found
