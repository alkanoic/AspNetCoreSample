#!/usr/bin/env python3
"""docs の「関連文書」をフロントマター(YAML)から本文の箇条書きへ展開・検査する。

フロントマター（正）:
    ---
    related:
      - path: ../architecture/webapi.md   # このファイルからの相対パス
        note: "Web API の実装規則"         # 関係の説明（省略可）
    ---

本文（生成物・手編集禁止。ファイル末尾のマーカー内。無ければ末尾に追加される）:
    <!-- related:begin -->
    <!-- 自動生成: ... -->
    ## 関連文書

    *この一覧は ... 自動生成しています。*

    - [タイトル](../architecture/webapi.md) — Web API の実装規則
    <!-- related:end -->

使い方:
    python3 tools/doclinks/related.py            # 検査（ずれ・リンク先なしで 1）
    python3 tools/doclinks/related.py --write    # マーカー内を再生成
"""
import re
import sys
from pathlib import Path

BEGIN, END = "<!-- related:begin -->", "<!-- related:end -->"
GENERATED = (
    "<!-- 自動生成: このブロックは frontmatter の related から tools/doclinks/related.py が生成する。"
    "手編集禁止（直すときは frontmatter を編集し python3 tools/doclinks/related.py --write） -->"
)
NOTICE = "*この一覧は、このファイル先頭の frontmatter（`related`）から `tools/doclinks/related.py` が自動生成しています。*"
ITEM = re.compile(r"^\s+-\s+path:\s*(.+?)\s*$")
NOTE = re.compile(r"^\s+note:\s*(.+?)\s*$")


def unquote(v: str) -> str:
    if len(v) >= 2 and v[0] == v[-1] and v[0] in "\"'":
        return v[1:-1]
    return v


def split_frontmatter(lines):
    """(フロントマター行のリスト, 本文開始インデックス)。なければ ([], 0)。"""
    if lines and lines[0].strip() == "---":
        for i in range(1, len(lines)):
            if lines[i].strip() == "---":
                return lines[1:i], i + 1
    return [], 0


def parse_related(fm):
    items, in_block = [], False
    for line in fm:
        if re.match(r"^related:\s*$", line):
            in_block = True
            continue
        if in_block and line and not line[0].isspace():
            in_block = False
        if not in_block:
            continue
        if m := ITEM.match(line):
            items.append({"path": unquote(m.group(1)), "note": ""})
        elif (m := NOTE.match(line)) and items:
            items[-1]["note"] = unquote(m.group(1))
    return items


def h1(path: Path):
    in_fence = False
    lines = path.read_text(encoding="utf-8").splitlines()
    _, start = split_frontmatter(lines)
    for line in lines[start:]:
        if line.startswith("```"):
            in_fence = not in_fence
        if not in_fence and line.startswith("# "):
            return line[2:].strip()
    return path.stem


def render(md: Path, items, errors):
    out = [BEGIN, GENERATED, "## 関連文書", "", NOTICE, ""]
    for it in items:
        dest = md.parent / it["path"]
        if not dest.is_file():
            errors.append(f"{md}: related の参照先がありません -> {it['path']}")
            continue
        text = f"- [{h1(dest)}]({it['path']})"
        out.append(text + (f" — {it['note']}" if it["note"] else ""))
    out.append(END)
    return out


def process(md: Path, write: bool, errors):
    lines = md.read_text(encoding="utf-8").split("\n")
    fm, body = split_frontmatter(lines)
    items = parse_related(fm)
    has_block = BEGIN in lines
    if not items and not has_block:
        return False
    if not items:
        errors.append(f"{md}: マーカーはあるが frontmatter に related がありません")
        return False
    if has_block:
        b = lines.index(BEGIN)
        if END not in lines or lines.index(END) < b:
            errors.append(f"{md}: {END} がありません")
            return False
        rest = lines[:b] + lines[lines.index(END) + 1:]
    else:
        rest = lines
    # 末尾の空行を整理し、空行 1 つを挟んで末尾にブロックを置く（二重の空行も畳む）
    while rest and rest[-1] == "":
        rest.pop()
    compact = []
    for line in rest:
        if line == "" and compact and compact[-1] == "":
            continue
        compact.append(line)
    new = compact + [""] + render(md, items, errors) + [""]
    if new == lines:
        return False
    if write:
        md.write_text("\n".join(new), encoding="utf-8")
    else:
        errors.append(f"{md}: 関連文書が frontmatter と一致しません（--write で再生成）")
    return True


def main(argv):
    write = "--write" in argv
    roots = [Path(a) for a in argv[1:] if not a.startswith("--")] or [Path("docs")]
    errors, changed = [], 0
    for root in roots:
        for md in sorted(root.rglob("*.md")):
            changed += process(md, write, errors)
    for e in errors:
        print(e)
    if errors:
        return 1
    print(f"ok: 関連文書は最新です" if not write else f"ok: {changed} ファイルを更新しました")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
