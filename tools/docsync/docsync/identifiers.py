"""文書に書かれたコードの識別子とファイルのパスが、リポジトリに実在することを検査する。

改名や削除で、文書だけが古い名前のまま残るのを防ぐ。
.NET の型やビルド結果など、リポジトリにない名前やパスを書くときは、その文書に次の行を書いて除外する。
    <!-- identifiers:ignore TestServer -->
"""

from __future__ import annotations

from dataclasses import dataclass
from fnmatch import fnmatchcase
from pathlib import Path, PurePosixPath
import re
import subprocess

from .checks import Issue

# 語が 2 つ以上つながった PascalCase。<機能>EndpointsTest や *EndpointsTest のような書式の一部は除く
IDENTIFIER = re.compile(r"(?<![\w>*-])[A-Z][a-z0-9]+(?:[A-Z][A-Za-z0-9]*)+(?![\w-])")
CODE_SPAN = re.compile(r"(`+)(.+?)\1(?!`)")
IGNORE = re.compile(r"^<!-- identifiers:ignore (\S.*?) -->$")
SOURCE_FILE = re.compile(
    r"[\w\]*]\.(?:cs|cshtml|csproj|sln|props|razor|proto|tt|sql|a5er|py|sh|ps1|ya?ml|json|config|ts|mts|vue|js|mjs|css|java|md)$"
)
# <機能> や AGG-xxx-nnn のような書式、URL、コマンドの展開を含むものは、パスとして照合できない
NOT_A_PATH = re.compile(r"[<>$@:()\"'…]|xxx|^[/~]|\.\.\.")
# 語の辞書に入れないファイル。文書どうしで古い名前を認め合わないようにし、検査自身のテストデータも除く
NOT_SOURCE = (".md", ".svg", ".lock", "-lock.json", "-lock.yaml")
DOCSYNC_DIR = "tools/docsync/"


@dataclass(frozen=True)
class SourceIndex:
    words: frozenset[str]
    paths: frozenset[str]
    top_directories: frozenset[str]

    def has_path(self, path: str) -> bool:
        """リポジトリのルートからのパスか、途中のフォルダからのパス(Endpoints/TokenEndpoints.cs など)が実在するか。"""
        if "*" in path or "{" in path:
            patterns = [path.replace("**/", "*").replace("**", "*")]
            while match := re.search(r"\{([^{}]*)\}", patterns[0]):
                patterns = [p.replace(match.group(0), option) for p in patterns for option in match.group(1).split(",")]
            return any(fnmatchcase(p, q) or fnmatchcase(p, "*/" + q) for p in self.paths for q in patterns)
        return path in self.paths or any(p.endswith("/" + path) for p in self.paths)


def build_index(files: dict[str, str]) -> SourceIndex:
    """リポジトリのファイル(相対パスと内容)から、語とパスの索引を作る。"""
    words: set[str] = set()
    paths: set[str] = set()
    for name, text in files.items():
        paths.add(name)
        paths.update(str(parent) for parent in PurePosixPath(name).parents if str(parent) != ".")
        if not name.endswith(NOT_SOURCE) and not name.startswith(DOCSYNC_DIR):
            words.update(re.findall(r"\w+", name))
            words.update(re.findall(r"\w+", text))
    return SourceIndex(frozenset(words), frozenset(paths), frozenset(p for p in paths if "/" not in p and p not in files))


def load_index(root: Path) -> SourceIndex:
    # まだ git add していない新しいファイルも含める。ビルド結果など .gitignore の対象は含めない
    listed = subprocess.run(
        ["git", "-C", str(root), "ls-files", "-z", "--cached", "--others", "--exclude-standard"],
        check=True, capture_output=True, text=True, encoding="utf-8",
    ).stdout
    files: dict[str, str] = {}
    for name in listed.split("\0"):
        path = root / name
        if name and path.is_file():
            readable = not name.endswith(NOT_SOURCE)
            files[name] = path.read_text(encoding="utf-8", errors="ignore") if readable else ""
    return build_index(files)


def _is_path(token: str, index: SourceIndex) -> bool:
    if NOT_A_PATH.search(token):
        return False
    if SOURCE_FILE.search(token):
        return True
    return "/" in token and token.split("/", 1)[0] in index.top_directories


def check_identifiers(path: Path, text: str, index: SourceIndex) -> list[Issue]:
    issues: list[Issue] = []
    ignored: dict[str, int] = {}
    used: set[str] = set()
    missing: list[tuple[int, str, str]] = []
    fence = ""
    for number, line in enumerate(text.splitlines(), 1):
        marker = re.match(r"\s*(`{3,}|~{3,})", line)
        if marker and (not fence or marker.group(1).startswith(fence)):
            fence = "" if fence else marker.group(1)
            continue
        if fence:
            continue
        if match := IGNORE.match(line.strip()):
            ignored.update(dict.fromkeys(match.group(1).split(), number))
            continue
        for _, span in CODE_SPAN.findall(line):
            for token in span.split():
                if _is_path(token, index):
                    if not index.has_path(token.removeprefix("./").rstrip("/")):
                        missing.append((number, "パスがリポジトリ", token))
                elif not token.startswith("/") and "://" not in token:
                    missing += [(number, "識別子がソース", name) for name in IDENTIFIER.findall(token) if name not in index.words]
    for number, kind, name in missing:
        if name in ignored:
            used.add(name)
        else:
            issues.append(Issue(path, f"{number} 行目の{kind}にありません: {name}"))
    for name, number in ignored.items():
        if name not in used:
            issues.append(Issue(path, f"{number} 行目の identifiers:ignore は不要です: {name}"))
    return issues
