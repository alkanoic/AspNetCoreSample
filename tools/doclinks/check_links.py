#!/usr/bin/env python3
"""docs/ 配下の Markdown の相対リンク切れを検出する（標準ライブラリのみ・高速）。

- `[text](target)` と参照定義 `[id]: target` を対象にする。
- http(s)/mailto 等の外部リンクと `#anchor` のみのリンクは対象外。
- コードフェンス内・インラインコード内は無視する。
- target の `#anchor` / `?query` は取り除き、ファイル/ディレクトリの実在だけを検査する。
- 切れがあれば 1 を返す（lefthook 用の高速チェック。CI は `zensical build --strict` が正で、アンカー切れも検出する）。

使い方: python3 tools/doclinks/check_links.py [docs ディレクトリ(既定: docs)]
"""
import re
import sys
from pathlib import Path
from urllib.parse import unquote

INLINE = re.compile(r"\[[^\]]*\]\(\s*<?([^)\s>]+)>?(?:\s+\"[^\"]*\")?\s*\)")
REFDEF = re.compile(r"^\s{0,3}\[[^\]]+\]:\s*<?(\S+?)>?(?:\s+.*)?$")
FENCE = re.compile(r"^\s*(```|~~~)")
CODE_SPAN = re.compile(r"`[^`]*`")
EXTERNAL = re.compile(r"^(?:[a-zA-Z][a-zA-Z0-9+.-]*:|//)")


def iter_links(path: Path):
    in_fence = False
    for no, line in enumerate(path.read_text(encoding="utf-8").splitlines(), 1):
        if FENCE.match(line):
            in_fence = not in_fence
            continue
        if in_fence:
            continue
        text = CODE_SPAN.sub("", line)
        for m in INLINE.finditer(text):
            yield no, m.group(1)
        m = REFDEF.match(text)
        if m:
            yield no, m.group(1)


def main(argv):
    root = Path(argv[1] if len(argv) > 1 else "docs")
    if not root.is_dir():
        print(f"ディレクトリが見つかりません: {root}", file=sys.stderr)
        return 2
    broken = 0
    files = sorted(root.rglob("*.md"))
    for md in files:
        for no, target in iter_links(md):
            if EXTERNAL.match(target) or target.startswith("#"):
                continue
            ref = unquote(re.split(r"[#?]", target, maxsplit=1)[0])
            if not ref:
                continue
            dest = (root / ref.lstrip("/")) if ref.startswith("/") else (md.parent / ref)
            if not dest.exists():
                print(f"{md}:{no}: リンク切れ -> {target}")
                broken += 1
    if broken:
        print(f"NG: {broken} 件のリンク切れ ({len(files)} ファイル検査)")
        return 1
    print(f"ok: リンク切れなし ({len(files)} ファイル検査)")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
