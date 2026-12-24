#!/usr/bin/env python3
"""文書サイトのメニュー（.nav.yml）と docs/ のファイルの過不足を検出する（標準ライブラリのみ・高速）。

- メニューからたどれない Markdown（追加漏れ）と、メニューに書かれた実在しないファイルを報告する。
- フォルダーの項目は、そのフォルダーの .nav.yml に従う。.nav.yml がなければ、配下の Markdown をすべて載せたとみなす。
- 読めるのは、このリポジトリで使う `- パス` と `- 名前: パス` の 1 階層だけ。ほかの書き方はエラーにする。

使い方: python3 tools/doclinks/check_nav.py [docs ディレクトリ(既定: docs)]
"""
import re
import sys
from pathlib import Path

NAV_FILE = ".nav.yml"
ENTRY = re.compile(r"^\s*-\s+(?:[^:#]+:\s+)?(\S+)\s*$")
IGNORED = re.compile(r"^\s*(?:#.*)?$")


def read_entries(nav: Path) -> tuple[list[str], list[str]]:
    """メニューの項目のパスと、読めない行のメッセージを返す。"""
    entries: list[str] = []
    errors: list[str] = []
    for number, line in enumerate(nav.read_text(encoding="utf-8").splitlines(), 1):
        if IGNORED.match(line) or line.rstrip() == "nav:":
            continue
        match = ENTRY.match(line)
        if match:
            entries.append(match.group(1).strip("\"'"))
        else:
            errors.append(f"{nav}:{number}: 読めない書き方です（- パス か - 名前: パス にしてください）: {line.strip()}")
    return entries, errors


def collect(directory: Path, errors: list[str]) -> set[Path]:
    """フォルダーのメニューからたどれる Markdown を集める。"""
    nav = directory / NAV_FILE
    if not nav.is_file():
        return set(directory.rglob("*.md"))
    listed: set[Path] = set()
    entries, invalid = read_entries(nav)
    errors.extend(invalid)
    for entry in entries:
        target = directory / entry
        if target.is_dir():
            listed |= collect(target, errors)
        elif target.is_file():
            listed.add(target)
        else:
            errors.append(f"{nav}: メニューの項目が実在しません: {entry}")
    return listed


def check(root: Path) -> list[str]:
    errors: list[str] = []
    listed = collect(root, errors)
    for path in sorted(set(root.rglob("*.md")) - listed):
        # 追加する場所として、最も近い .nav.yml を示す
        nav = next((p / NAV_FILE for p in path.parents if (p / NAV_FILE).is_file()), root / NAV_FILE)
        errors.append(f"{path}: メニューにありません（{nav} に追加してください）")
    return errors


def main(argv: list[str]) -> int:
    root = Path(argv[1] if len(argv) > 1 else "docs")
    if not root.is_dir():
        print(f"ディレクトリが見つかりません: {root}", file=sys.stderr)
        return 2
    errors = check(root)
    for error in errors:
        print(error)
    if errors:
        print(f"NG: {len(errors)} 件")
        return 1
    print("ok: メニューと docs のファイルが一致しています")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
