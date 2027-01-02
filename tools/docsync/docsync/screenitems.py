"""画面設計書の「画面固有」の振る舞いと、画面に共通の振る舞いについて、E2E テストの対応を照合する。

設計書には ID を付けて 1 行で書き、E2E には、確かめる箇所の直前に同じ行をコメントで書く。
    - SCR-WRK-010-08: 状態=下書き、かつ明細1件以上で活性
    // SCR-WRK-010-08: 状態=下書き、かつ明細1件以上で活性
共通の振る舞い(COM)は、展開した画面ごとに確かめる。コメントには、画面 ID と組の ID を書く。
    // SCR-WRK-010/COM-SCR-001-02: 権限エラーのときは、操作する権限がないことを画面上部に表示する
"""

from __future__ import annotations

from dataclasses import dataclass
from pathlib import Path
import re

from .checks import COMMON_ITEM, COMMON_SECTION, Issue
from .decisions import SKIPPED, TEST_ATTRIBUTE
from .parser import ScreenDoc

SCREEN_SPECIFIC = "### 画面固有"
ITEM = re.compile(r"^- (SCR-[A-Z0-9]+-\d+-\d+): (\S.*)$")
ITEM_COMMENT = re.compile(r"^\s*//\s*(SCR-[A-Z0-9]+-\d+(?:-\d+|/COM-[A-Z0-9]+-\d+-\d+)):\s*(.*?)\s*$")
VERIFICATION = re.compile(r"\bExpect\(|\bAssert\.|\.WaitForURLAsync\(")


@dataclass(frozen=True)
class ItemComment:
    path: Path
    line: int
    item_id: str
    text: str
    in_test: bool
    skipped: bool
    verified: bool


def parse_items(screen: ScreenDoc) -> tuple[dict[str, str], list[Issue]]:
    """「画面固有」の節の箇条書きと、展開した共通の振る舞いを、ID → 本文で返す。"""
    screen_id = screen.meta.get("id", "")
    items: dict[str, str] = {}
    issues: list[Issue] = []
    inside = False
    for number, line in enumerate(screen.text.splitlines(), 1):
        if line.startswith("#"):
            inside = line.strip() == SCREEN_SPECIFIC
        elif inside and line.lstrip().startswith("- "):
            match = ITEM.match(line)
            if match is None or not match.group(1).startswith(f"{screen_id}-"):
                issues.append(Issue(screen.path, f"{number} 行目の画面固有の振る舞いに ID がありません(- {screen_id}-01: 内容 の形で書いてください)"))
            elif match.group(1) in items:
                issues.append(Issue(screen.path, f"画面固有の振る舞いの ID が重複しています: {match.group(1)}"))
            else:
                items[match.group(1)] = match.group(2).strip()
    # 展開した本文ではなく正を読む(展開が古いときも、正しい文で照合するため)
    for marker in screen.markers:
        group = screen.common.operations.get(marker.operation_id) if screen.common else None
        for line in group.sections.get(COMMON_SECTION, "").splitlines() if group else ():
            if match := COMMON_ITEM.match(line):
                items[f"{screen_id}/{match.group(1)}"] = match.group(2).strip()
    return items, issues


def parse_item_comments(path: Path, text: str) -> list[ItemComment]:
    lines = text.splitlines()
    comments: list[ItemComment] = []
    for index, line in enumerate(lines):
        if not (match := ITEM_COMMENT.match(line)):
            continue
        attribute = next((i for i in range(index, -1, -1) if TEST_ATTRIBUTE.match(lines[i]) or lines[i].rstrip() == "    }"), None)
        in_test = attribute is not None and TEST_ATTRIBUTE.match(lines[attribute]) is not None
        # 続けて書いたコメントは、同じ箇所で確かめるものとみなす
        start = index + 1
        while start < len(lines) and lines[start].lstrip().startswith("//"):
            start += 1
        verified = False
        for following in lines[start:]:
            if ITEM_COMMENT.match(following) or following.rstrip() == "    }":
                break
            if VERIFICATION.search(following) and not following.lstrip().startswith("//"):
                verified = True
                break
        skipped = in_test and SKIPPED.search(lines[attribute]) is not None
        comments.append(ItemComment(path, index + 1, match.group(1), match.group(2), in_test, skipped, verified))
    return comments


def check_e2e(screens: list[ScreenDoc], e2e_root: Path) -> list[Issue]:
    """画面固有の振る舞いごとに、E2E で確かめていることを検査する。"""
    if not e2e_root.is_dir():
        return [Issue(e2e_root, "E2E テストのフォルダがありません")]
    comments = [
        comment
        for path in sorted(e2e_root.rglob("*.cs"))
        if not {"bin", "obj"} & set(path.relative_to(e2e_root).parts)
        for comment in parse_item_comments(path, path.read_text(encoding="utf-8", errors="ignore"))
    ]
    written = {(comment.item_id, comment.text) for comment in comments}
    issues: list[Issue] = []
    defined: dict[str, str] = {}
    for screen in screens:
        items, item_issues = parse_items(screen)
        issues.extend(item_issues)
        defined.update(items)
        if screen.meta.get("code-status") == "planned":
            continue
        issues.extend(
            Issue(screen.path, f"画面固有の振る舞いを確かめる E2E がありません: // {item_id}: {text}")
            for item_id, text in items.items()
            if (item_id, text) not in written
        )
    for comment in comments:
        label = f"{comment.line} 行目: // {comment.item_id}: {comment.text}"
        if defined.get(comment.item_id) != comment.text:
            issues.append(Issue(comment.path, f"E2E に書かれた振る舞いが画面設計書にありません: {label}"))
        elif not comment.in_test:
            issues.append(Issue(comment.path, f"画面固有の振る舞いのコメントは、テストメソッドの中に書いてください: {label}"))
        elif comment.skipped:
            issues.append(Issue(comment.path, f"画面固有の振る舞いのテストがスキップされています: {label}"))
        elif not comment.verified:
            issues.append(Issue(comment.path, f"コメントの後に確認(Expect / Assert / WaitForURLAsync)がありません: {label}"))
    return issues
