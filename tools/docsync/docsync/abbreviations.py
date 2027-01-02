"""文書サイトで、エラーコードにマウスを重ねたときにメッセージを表示するための定義を生成する。

zensical.toml の pymdownx.snippets(auto_append)が、全ページの末尾に読み込む。
ページとして公開しないよう、拡張子は .md にしない。
"""

from __future__ import annotations

from pathlib import Path

from .parser import AggregateDoc


def abbreviations_path(docs_root: Path) -> Path:
    return docs_root / "ssot" / "errors.abbr.txt"


def render_abbreviations(aggregates: list[AggregateDoc]) -> str:
    return "".join(f"*[{error.code}]: {error.message}\n" for aggregate in aggregates for error in aggregate.errors)
