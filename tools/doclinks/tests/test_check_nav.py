"""check_nav.py の単体テスト。実際の docs の一時コピーを壊して、検出することを確かめる。"""
from pathlib import Path
import shutil
import sys
import tempfile
import unittest

REPO_ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(REPO_ROOT / "tools" / "doclinks"))

from check_nav import check  # noqa: E402

SCREENS_NAV = "design/screens/.nav.yml"
SCREEN = "SCR-WRK-111_勤務実績一覧.md"


class CheckNavTest(unittest.TestCase):
    def _errors(self, edit) -> list[str]:
        with tempfile.TemporaryDirectory() as temp_dir:
            root = Path(temp_dir) / "docs"
            shutil.copytree(REPO_ROOT / "docs", root)
            edit(root)
            return check(root)

    @staticmethod
    def _replace(name: str, old: str, new: str):
        def edit(root: Path) -> None:
            text = (root / name).read_text(encoding="utf-8")
            assert old in text
            (root / name).write_text(text.replace(old, new), encoding="utf-8")

        return edit

    def test_committed_docs_match(self) -> None:
        self.assertEqual([], check(REPO_ROOT / "docs"))

    def test_problems_are_reported(self) -> None:
        cases = (
            ("追加漏れ", self._replace(SCREENS_NAV, f"  - {SCREEN}\n", ""), f"{SCREEN}: メニューにありません"),
            ("消したファイル", lambda root: (root / "design/screens" / SCREEN).unlink(), f"実在しません: {SCREEN}"),
            ("読めない書き方", self._replace(SCREENS_NAV, f"  - {SCREEN}", "  sort: asc"), "読めない書き方です"),
        )
        for name, edit, expected in cases:
            with self.subTest(name):
                errors = self._errors(edit)
                self.assertTrue(any(expected in error for error in errors), errors)

    def test_folder_missing_from_parent_is_reported(self) -> None:
        errors = self._errors(self._replace("design/.nav.yml", "  - 画面(SCR): screens\n", ""))
        self.assertEqual(len(list((REPO_ROOT / "docs/design/screens").glob("*.md"))), len(errors))

    def test_folder_without_nav_lists_everything(self) -> None:
        self.assertEqual([], self._errors(lambda root: (root / SCREENS_NAV).unlink()))


if __name__ == "__main__":
    unittest.main()
