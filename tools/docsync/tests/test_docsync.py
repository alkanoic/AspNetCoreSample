import shutil
import sys
import tempfile
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(REPO_ROOT / "tools" / "docsync"))

from docsync.checks import check_docs, expand_screen  # noqa: E402
from docsync.parser import load_docs  # noqa: E402

DOCS_ROOT = REPO_ROOT / "docs" / "design"


class DocSyncTest(unittest.TestCase):
    def test_sample_docs_are_valid(self) -> None:
        aggregates, screens = load_docs(DOCS_ROOT)
        self.assertEqual(2, len(aggregates))
        self.assertEqual(1, len(screens))
        self.assertEqual([], [str(issue) for issue in check_docs(aggregates, screens)])

    def test_expand_is_idempotent(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            docs_root = Path(temp_dir) / "design"
            shutil.copytree(DOCS_ROOT, docs_root)
            aggregates, screens = load_docs(docs_root)
            screen = screens[0]
            first, issues = expand_screen(screen, aggregates)
            self.assertEqual([], issues)
            screen.path.write_text(first, encoding="utf-8")
            aggregates, screens = load_docs(docs_root)
            second, issues = expand_screen(screens[0], aggregates)
            self.assertEqual([], issues)
            self.assertEqual(first, second)

    def test_missing_marker_reference_is_reported(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            docs_root = Path(temp_dir) / "design"
            shutil.copytree(DOCS_ROOT, docs_root)
            screen_path = docs_root / "screens" / "SCR-WRK-010_勤務予定登録.md"
            text = screen_path.read_text(encoding="utf-8")
            screen_path.write_text(
                text.replace("OP-WRK-001#業務ルール", "OP-WRK-999#業務ルール"),
                encoding="utf-8",
            )
            aggregates, screens = load_docs(docs_root)
            messages = [issue.message for issue in check_docs(aggregates, screens)]
            self.assertTrue(any("OP-WRK-999#業務ルール" in message for message in messages))

    def test_unlisted_write_table_is_reported(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            docs_root = Path(temp_dir) / "design"
            shutil.copytree(DOCS_ROOT, docs_root)
            aggregate_path = docs_root / "ssot" / "aggregates" / "AGG-WRK-001_勤務予定.md"
            text = aggregate_path.read_text(encoding="utf-8")
            aggregate_path.write_text(
                text.replace(
                    "| WORK_SCHEDULE | UPDATE | 状態=確定、確定日時・確定者を設定 |",
                    "| UNKNOWN_TABLE | UPDATE | 状態=確定、確定日時・確定者を設定 |",
                ),
                encoding="utf-8",
            )
            aggregates, screens = load_docs(docs_root)
            messages = [issue.message for issue in check_docs(aggregates, screens)]
            self.assertTrue(any("UNKNOWN_TABLE" in message for message in messages))


if __name__ == "__main__":
    unittest.main()
