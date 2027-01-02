import re
import shutil
import sys
import tempfile
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(REPO_ROOT / "tools" / "docsync"))

from docsync.coverage import check_decision_coverage  # noqa: E402
from docsync.checks import (  # noqa: E402
    check_code_root,
    check_docs,
    check_screens_impl,
    check_tests,
    expand_screen,
    parse_code_states,
    parse_doc_states,
)
from docsync.agreement import agreement_files, count_states  # noqa: E402
from docsync.apilist import check_api_paths, expand_api_lists, load_operations  # noqa: E402
from docsync.cli import main as docsync_main  # noqa: E402
from docsync.ddl import render_ddl, split_header  # noqa: E402
from docsync.generate import generated_files, render_typescript  # noqa: E402
from docsync.identifiers import build_index, check_identifiers  # noqa: E402
from docsync.independence import SCREEN_ALLOWED_SECTIONS, find_method_terms  # noqa: E402
from docsync.openitems import count_open, expand_operations, parse_open_items  # noqa: E402
from docsync.parser import ParseError, get_section, load_docs  # noqa: E402
from docsync.schema import check_schema, parse_ddl  # noqa: E402
from docsync.screenfields import check_screen_fields, parse_vue  # noqa: E402
from docsync.screenitems import check_e2e  # noqa: E402

DOCS_ROOT = REPO_ROOT / "docs" / "design"


class DocSyncTest(unittest.TestCase):
    def test_sample_docs_are_valid(self) -> None:
        aggregates, screens = load_docs(DOCS_ROOT)
        self.assertEqual(3, len(aggregates))
        self.assertGreater(len(screens), 0)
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

    def test_last_section_excludes_related_block(self) -> None:
        aggregates, _ = load_docs(DOCS_ROOT)
        self.assertEqual(
            "- 検索条件: 期間、従業員、状態。同じ勤務日は ID 順。ページング",
            get_section(aggregates, "OP-WRK-011", "事後条件・排他"),
        )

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
                    "| WORK_SCHEDULE | UPDATE | 状態=確定",
                    "| UNKNOWN_TABLE | UPDATE | 状態=確定",
                ),
                encoding="utf-8",
            )
            aggregates, screens = load_docs(docs_root)
            messages = [issue.message for issue in check_docs(aggregates, screens)]
            self.assertTrue(any("UNKNOWN_TABLE" in message for message in messages))

    def test_states_are_extracted_from_doc_and_code(self) -> None:
        aggregates, _ = load_docs(DOCS_ROOT)
        wrk001 = next(a for a in aggregates if a.id == "AGG-WRK-001")
        self.assertEqual({"下書き", "確定"}, parse_doc_states(wrk001.text))
        code_dir = REPO_ROOT / "src" / "AspNetCoreSample.WebApi" / "Features" / "WorkSchedules"
        code_states, files = parse_code_states(code_dir)
        self.assertEqual({"下書き", "確定"}, code_states)
        self.assertEqual(1, len(files))

    def test_state_mismatch_is_reported(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            code_root = Path(temp_dir) / "code"
            shutil.copytree(
                REPO_ROOT / "src" / "AspNetCoreSample.WebApi" / "Features",
                code_root / "Features",
            )
            status = next((code_root / "Features").rglob("WorkScheduleStatus.cs"))
            status.write_text(
                status.read_text(encoding="utf-8").replace("<summary>確定</summary>", "<summary>承認済み</summary>"),
                encoding="utf-8",
            )
            aggregates, _ = load_docs(DOCS_ROOT)
            wrk001 = [a for a in aggregates if a.id == "AGG-WRK-001"]
            messages = [issue.message for issue in check_code_root(wrk001, code_root)]
            self.assertIn("設計書の状態がコードにありません: 確定", messages)
            self.assertIn("コードの状態が設計書の状態遷移図にありません: 承認済み", messages)


class CodeStatusTest(unittest.TestCase):
    def test_planned_aggregate_skips_code_checks_and_others_do_not(self) -> None:
        aggregates, _ = load_docs(DOCS_ROOT)
        code_root = REPO_ROOT / "src" / "AspNetCoreSample.WebApi"
        self.assertEqual([], [str(i) for i in check_code_root(aggregates, code_root)])
        with tempfile.TemporaryDirectory() as temp_dir:
            self.assertTrue(
                any("WRK-002" in str(i.path) for i in check_code_root(aggregates, Path(temp_dir)))
            )  # 実装済みの塊は検査される

            # AGG-WRK-002 を planned にした設計書では、その塊だけコードの検査が省かれる
            docs_root = Path(temp_dir) / "design"
            shutil.copytree(DOCS_ROOT, docs_root)
            agg2 = next((docs_root / "ssot" / "aggregates").glob("AGG-WRK-002_*.md"))
            agg2.write_text(
                agg2.read_text(encoding="utf-8").replace("code: Features/WorkActuals\n", "code: Features/WorkActuals\ncode-status: planned\n", 1),
                encoding="utf-8",
            )
            planned, _ = load_docs(docs_root)
            issues = check_code_root(planned, Path(temp_dir) / "empty")
            self.assertTrue(any("WRK-001" in str(i.path) for i in issues))
            self.assertFalse(any("WRK-002" in str(i.path) for i in issues))


AGG1 = "AGG-WRK-001_勤務予定.md"


ITEM_ROW = "| OPEN-WRK-002 | 予定登録権限の判定方式(権限の持ち方)。現状は認証済みであることのみを要求する | OP-WRK-001 | 未確定 |\n"
ITEM_SECTION = "## 未確定事項\n| ID | 内容 | 影響する操作 | 状態 |\n|---|---|---|---|\n" + ITEM_ROW + "\n"


def with_open_item(text: str) -> str:
    """実データの未確定事項を除き、検査の対象となる未確定事項を 1 件だけにした設計書本文を返す。"""
    text = re.sub(r"^## 未確定事項\n.*?(?=^## )", "", text, flags=re.M | re.S)
    text = re.sub(r"\(OPEN-WRK-\d+\)", "", text)
    text = text.replace("## 操作\n", ITEM_SECTION + "## 操作\n", 1)
    return text.replace("#### 業務ルール\n", "#### 業務ルール\n- 登録の権限(判定方式は未確定: OPEN-WRK-002)\n", 1)


class OpenItemTest(unittest.TestCase):
    def _messages(self, replace: tuple[str, str] | None = None, extra_body: str = "") -> list[str]:
        with tempfile.TemporaryDirectory() as temp_dir:
            docs_root = Path(temp_dir) / "design"
            shutil.copytree(DOCS_ROOT, docs_root)
            path = docs_root / "ssot" / "aggregates" / AGG1
            text = with_open_item(path.read_text(encoding="utf-8"))
            if replace:
                self.assertIn(replace[0], text)
                text = text.replace(*replace)
            path.write_text(text + extra_body, encoding="utf-8")
            aggregates, screens = load_docs(docs_root)
            return [issue.message for issue in check_docs(aggregates, screens)]

    def test_sample_has_open_items(self) -> None:
        aggregates, _ = load_docs(DOCS_ROOT)
        self.assertEqual(sum(len(parse_open_items(a.text)[0]) for a in aggregates), count_open(aggregates))
        items, errors = parse_open_items(with_open_item(aggregates[0].text))
        self.assertEqual([], errors)
        self.assertEqual(["OPEN-WRK-002"], [item.id for item in items])

    def test_operation_range_is_expanded(self) -> None:
        self.assertEqual(
            ["OP-WRK-001", "OP-WRK-002", "OP-WRK-003", "OP-WRK-004"],
            sorted(expand_operations("OP-WRK-001〜004")),
        )
        self.assertEqual(["OP-WRK-010", "OP-WRK-011"], sorted(expand_operations("OP-WRK-010, OP-WRK-011")))

    def test_resolved_item_must_be_removed(self) -> None:
        messages = self._messages(("OP-WRK-001 | 未確定 |", "OP-WRK-001 | 解決済 |"))
        self.assertTrue(any("解決済みの未確定事項は表から削除してください: OPEN-WRK-002" in m for m in messages))

    def test_invalid_status_is_reported(self) -> None:
        messages = self._messages(("OP-WRK-001 | 未確定 |", "OP-WRK-001 | 保留 |"))
        self.assertTrue(any("状態は" in m and "OPEN-WRK-002" in m for m in messages))

    def test_unknown_operation_is_reported(self) -> None:
        messages = self._messages(("OP-WRK-001 | 未確定 |", "OP-WRK-001〜009 | 未確定 |"))
        self.assertTrue(any("影響する操作が存在しません: OP-WRK-005" in m for m in messages))

    def test_unreferenced_item_is_reported(self) -> None:
        messages = self._messages(("(判定方式は未確定: OPEN-WRK-002)", ""))
        self.assertTrue(any("どこからも参照されていません: OPEN-WRK-002" in m for m in messages))

    def test_reference_to_unknown_item_is_reported(self) -> None:
        messages = self._messages(extra_body="\n- 参照: OPEN-WRK-999\n")
        self.assertTrue(any("表にない未確定事項を参照しています: OPEN-WRK-999" in m for m in messages))

    def test_duplicate_and_bad_id_are_reported(self) -> None:
        messages = self._messages((ITEM_ROW, ITEM_ROW + ITEM_ROW))
        self.assertTrue(any("重複しています: OPEN-WRK-002" in m for m in messages))
        messages = self._messages(("| OPEN-WRK-002 |", "| OPEN-XXX-002 |"))
        self.assertTrue(any("塊コードが WRK ではありません: OPEN-XXX-002" in m for m in messages))

    def test_stale_index_is_detected_and_fixed(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            docs_root = Path(temp_dir) / "design"
            shutil.copytree(DOCS_ROOT, docs_root)
            index = docs_root / "index.md"
            index.write_text(index.read_text(encoding="utf-8").replace("<!-- docsync:open-items:end -->", "古い内容\n<!-- docsync:open-items:end -->", 1), encoding="utf-8")
            self.assertEqual(1, docsync_main(["check", "--docs", str(docs_root)]))
            self.assertEqual(0, docsync_main(["expand", "--docs", str(docs_root)]))
            self.assertEqual(0, docsync_main(["check", "--docs", str(docs_root)]))


class CodeAlignmentTest(unittest.TestCase):
    """エラーメッセージ・エンドポイント・DT のテスト参照の照合。"""

    FEATURES = REPO_ROOT / "src" / "AspNetCoreSample.WebApi" / "Features"
    TESTS = REPO_ROOT / "tests" / "AspNetCoreSample.WebApi.Test"

    def _wrk001(self):
        aggregates, _ = load_docs(DOCS_ROOT)
        return [a for a in aggregates if a.id == "AGG-WRK-001"]

    def _copy_code(self, temp_dir: str) -> Path:
        code_root = Path(temp_dir) / "code"
        shutil.copytree(self.FEATURES, code_root / "Features")
        return code_root

    def test_sample_is_aligned(self) -> None:
        aggregates, _ = load_docs(DOCS_ROOT)
        self.assertEqual([], [str(i) for i in check_tests(aggregates, self.TESTS)])

    def test_error_message_mismatch_is_reported(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            code_root = self._copy_code(temp_dir)
            errors = next((code_root / "Features").rglob("WorkScheduleErrors.cs"))
            errors.write_text(
                errors.read_text(encoding="utf-8").replace("従業員が存在しません", "社員が存在しません"),
                encoding="utf-8",
            )
            messages = [i.message for i in check_code_root(self._wrk001(), code_root)]
            self.assertTrue(any("エラーメッセージが設計書とコードで異なります: WRK-E004" in m for m in messages))

    def test_error_message_of_another_operation_is_checked(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            code_root = self._copy_code(temp_dir)
            errors = next((code_root / "Features").rglob("WorkScheduleErrors.cs"))
            errors.write_text(
                errors.read_text(encoding="utf-8").replace("既に確定済みです", "確定済みです"),
                encoding="utf-8",
            )
            messages = [i.message for i in check_code_root(self._wrk001(), code_root)]
            self.assertTrue(any("WRK-E013" in m and "異なります" in m for m in messages))

    def test_missing_endpoint_is_reported(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            code_root = self._copy_code(temp_dir)
            endpoints = next((code_root / "Features").rglob("WorkSchedulesEndpoints.cs"))
            endpoints.write_text(
                endpoints.read_text(encoding="utf-8").replace("OP-WRK-011 一覧取得", "一覧取得"),
                encoding="utf-8",
            )
            messages = [i.message for i in check_code_root(self._wrk001(), code_root)]
            self.assertTrue(any("操作 OP-WRK-011 のエンドポイントがコードにありません" in m for m in messages))

    def _test_messages(self, old: str = "", new: str = "", doc_old: str = "", doc_new: str = "") -> list[str]:
        """テストか設計書の 1 か所を置き換えて照合する。"""
        with tempfile.TemporaryDirectory() as temp_dir:
            test_root = Path(temp_dir) / "tests"
            docs_root = Path(temp_dir) / "design"
            shutil.copytree(self.TESTS / "WorkScheduleTest", test_root / "WorkScheduleTest")
            shutil.copytree(self.TESTS / "WorkActualTest", test_root / "WorkActualTest")
            shutil.copytree(self.TESTS / "EmployeeTest", test_root / "EmployeeTest")
            shutil.copytree(DOCS_ROOT, docs_root)
            feature = next(test_root.rglob("WorkScheduleFeatureTest.cs"))
            document = next(docs_root.rglob("AGG-WRK-001_*.md"))
            for path, before, after in ((feature, old, new), (document, doc_old, doc_new)):
                text = path.read_text(encoding="utf-8")
                self.assertIn(before, text)
                path.write_text(text.replace(before, after, 1), encoding="utf-8")
            aggregates, _ = load_docs(docs_root)
            return [issue.message for issue in check_tests(aggregates, test_root)]

    def test_decision_table_rows_need_tests(self) -> None:
        self.assertEqual([], self._test_messages())
        row = "| 下書き | N | 不可 | WRK-E012 |"
        added = self._test_messages(doc_old=row, doc_new=row + "\n| 取消 | - | 不可 | WRK-E013 |")
        self.assertEqual(["判定表の行に対応するテストがありません: // DT-WRK-002: 取消 | - | 不可 | WRK-E013"], added)
        changed = self._test_messages(doc_old=row, doc_new="| 下書き | N | 可 | - |")
        self.assertEqual(2, len(changed))
        self.assertIn("対応するテストがありません: // DT-WRK-002: 下書き | N | 可 | -", changed[0])
        self.assertIn("テストに書かれた行が判定表にありません", changed[1])

    def test_decision_table_comment_must_belong_to_a_running_test(self) -> None:
        comment = "    // DT-WRK-002: 下書き | N | 不可 | WRK-E012\n"
        inline = '    [InlineData(true, true, false, true, false, true, false, "WRK-E004")]\n'
        for old, new, expected in (
            (comment, "", "対応するテストがありません"),
            (comment + "    [Fact]\n", comment, "の直前に書いてください"),
            (comment + "    [Fact]\n", comment + '    [Fact(Skip = "あとで")]\n', "スキップされています"),
            (inline, inline.replace("E004", "E002"), "結果を確かめていません(WRK-E004)"),
            ('AssertSingleErrorAsync("WRK-E012"', 'AssertSingleErrorAsync("WRK-E013"', "結果を確かめていません(WRK-E012)"),
        ):
            with self.subTest(expected):
                # 同じテストに書いた業務ルールのコメントも報告されるため、判定表の行だけを数える
                messages = [message for message in self._test_messages(old, new) if "業務ルール" not in message]
                self.assertEqual(1, len(messages), messages)
                self.assertIn(expected, messages[0])
        skipped = self._test_messages("    [Theory]\n    // DT-WRK-001: N", '    [Theory(Skip = "あとで")]\n    // DT-WRK-001: N')
        self.assertEqual(8, len(skipped), skipped)

    def test_examples_need_tests(self) -> None:
        row = "| 22:00〜29:01 | 登録できない |"
        comment = "    // EX-WRK-001: 22:00〜29:01 | 登録できない\n"
        premise = "(4 月 1 日に 22:00〜29:00 の予定があるとき)"
        for name, edit, expected in (
            ("行を変える", ("", "", row, "| 22:00〜29:01 | 登録できる |"), ["対応するテストがありません: // EX-WRK-001: 22:00〜29:01 | 登録できる", "テストに書かれた具体例が設計書にありません"]),
            ("前提を変える", ("", "", premise, premise.replace("29:00", "28:00")), ["// EX-WRK-002: 前提: 4 月 1 日に 22:00〜28:00", "テストに書かれた具体例が設計書にありません"]),
            ("理由だけを変える", ("", "", "| 翌日の 5:00 を過ぎる |", "| 5:00 を過ぎる |"), []),
            ("コメントを消す", (comment, "", "", ""), ["具体例に対応するテストがありません"]),
            # コメントだけを設計書に合わせ、テストの値を直し忘れた場合
            ("テストの値が違う", ('"22:00-29:01"', '"22:00-29:10"', "", ""), ["テストが具体例の値を使っていません(29:01)"]),
        ):
            with self.subTest(name):
                messages = self._test_messages(*edit)
                self.assertEqual(len(expected), len(messages), messages)
                for text, message in zip(expected, messages):
                    self.assertIn(text, message)

    def test_example_heading_needs_unique_id(self) -> None:
        heading = "**EX-WRK-002 具体例**"
        for new, expected in (("**具体例**", "の形で書いてください"), ("**EX-WRK-001 具体例**", "具体例の ID が重複しています: EX-WRK-001")):
            with self.subTest(expected), tempfile.TemporaryDirectory() as temp_dir:
                docs_root = Path(temp_dir) / "design"
                shutil.copytree(DOCS_ROOT, docs_root)
                path = next(docs_root.rglob("AGG-WRK-001_*.md"))
                text = path.read_text(encoding="utf-8")
                self.assertIn(heading, text)
                path.write_text(text.replace(heading, new, 1), encoding="utf-8")
                messages = [issue.message for issue in check_docs(*load_docs(docs_root))]
                self.assertTrue(any(expected in message for message in messages), messages)


class CommonUpdateTest(unittest.TestCase):
    """更新に共通の決まり(ssot/updates-common.md)と、塊の設計書・テストの照合。"""

    TESTS = REPO_ROOT / "tests" / "AspNetCoreSample.WebApi.Test"

    def _messages(self, name: str, old: str, new: str, with_tests: bool = False) -> list[str]:
        with tempfile.TemporaryDirectory() as temp_dir:
            docs_root = Path(temp_dir) / "design"
            shutil.copytree(DOCS_ROOT, docs_root)
            path = docs_root / "ssot" / name
            text = path.read_text(encoding="utf-8")
            self.assertIn(old, text)
            path.write_text(text.replace(old, new, 1), encoding="utf-8")
            aggregates, screens = load_docs(docs_root)
            issues = check_tests(aggregates, self.TESTS) if with_tests else check_docs(aggregates, screens)
            return [issue.message for issue in issues]

    def test_every_updating_operation_needs_a_test(self) -> None:
        item = "- COM-UPD-002-02: ROW_VERSION に 1 を加える"
        messages = self._messages("updates-common.md", item, item + "\n- COM-UPD-002-99: 新しい決まり", with_tests=True)
        operations = [f"OP-{i}" for i in ("EMP-002", "EMP-003", "EMP-004", "WRK-002", "WRK-003", "WRK-004", "WRK-102", "WRK-103", "WRK-104")]
        self.assertEqual([f"更新に共通の決まりに対応するテストがありません: // {op}/COM-UPD-002-99: 新しい決まり" for op in operations], messages)

    def test_new_operation_needs_tests_without_declaring_it(self) -> None:
        operation = (
            "### OP-EMP-005 休職\n#### 業務ルール\n- 休職にする\n\n#### データ更新仕様\n| テーブル | 操作 | 内容 |\n|---|---|---|\n"
            "| EMPLOYEE | UPDATE | 休職日を設定 |\n\n### OP-EMP-010 詳細取得\n"
        )
        messages = self._messages("aggregates/AGG-EMP-001_従業員.md", "### OP-EMP-010 詳細取得\n", operation, with_tests=True)
        self.assertEqual(3, len(messages), messages)
        self.assertTrue(all("// OP-EMP-005/COM-UPD-002-0" in message for message in messages), messages)

    def test_problems_are_reported(self) -> None:
        for name, old, new, expected in (
            ("updates-common.md", "何も変えない。開き直してから", "上書きする。開き直してから", "展開が最新ではありません"),
            ("updates-common.md", "- COM-UPD-002-02: ", "- COM-UPD-002-01: ", "重複しない ID で書いてください"),
            ("updates-common.md", "ROW_VERSION に 1 を加える", "API で ROW_VERSION に 1 を加える", "方式に依存する用語"),
            (f"aggregates/{AGG1}", "状態=確定、確定日時・確定者を設定 |", "状態=確定、更新者を設定 |", "共通の決まりは書かないでください(違うことだけを「- 例外: 内容」で書く): OP-WRK-003"),
            (f"aggregates/{AGG1}", "<!-- ssot:begin COM-UPD-002#業務ルール -->", "<!-- ssot:begin COM-UPD-009#業務ルール -->", "参照先が見つかりません: COM-UPD-009#業務ルール"),
            (f"aggregates/{AGG1}", "やり直しが必要なとき → WRK-E011", "やり直しが必要なとき → WRK-E010", "排他エラー(識別子 ConcurrencyConflict)のコードを書いてください"),
            (f"aggregates/{AGG1}", "## 更新に共通の決まり\n", "## 更新\n", "COM-UPD-002#業務ルール を展開してください"),
        ):
            with self.subTest(expected):
                messages = self._messages(name, old, new)
                self.assertTrue(any(expected in message for message in messages), messages)
        exception = self._messages(f"aggregates/{AGG1}", "#### 事後条件・排他\n- なし\n", "#### 事後条件・排他\n- 例外: 更新者を変えない\n")
        self.assertEqual([], exception)

    def test_expand_updates_aggregates_and_agreements(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            docs_root = Path(temp_dir) / "design"
            shutil.copytree(DOCS_ROOT, docs_root)
            common = docs_root / "ssot" / "updates-common.md"
            common.write_text(common.read_text(encoding="utf-8").replace("何も変えない。開き直してから", "保存しない。開き直してから", 1), encoding="utf-8")
            self.assertEqual(1, docsync_main(["expand", "--check", "--docs", str(docs_root)]))
            self.assertEqual(0, docsync_main(["expand", "--docs", str(docs_root)]))
            # 1 回の展開で、塊の設計書から作る合意用の文書まで反映する
            self.assertEqual(0, docsync_main(["expand", "--check", "--docs", str(docs_root)]))
            for path in (docs_root / "agreements").glob("AGR-*.md"):
                text = path.read_text(encoding="utf-8")
                self.assertIn("保存しない。開き直してから", text)
                self.assertIn("やり直しが必要なとき。「他のユーザーにより更新されています」と表示する", text)
                self.assertNotIn("ssot:", text)


class RuleTestsTest(unittest.TestCase):
    """操作の業務ルールの文とテストの照合(front matter に rule-tests: required がある塊だけ)。"""

    _messages = CommonUpdateTest._messages
    TESTS = CommonUpdateTest.TESTS

    def test_rule_without_test_is_reported(self) -> None:
        rule = "- 勤務日の新しい順に並べる\n"
        messages = self._messages(f"aggregates/{AGG1}", rule, rule + "- 10 件ずつ表示する\n- 判定: DT-WRK-001\n", with_tests=True)
        self.assertEqual(["業務ルールに対応するテストがありません: // OP-WRK-011: 10 件ずつ表示する"], messages)

    def test_changed_rule_is_reported_on_both_sides(self) -> None:
        messages = self._messages(f"aggregates/{AGG1}", "勤務日の新しい順に並べる", "勤務日の古い順に並べる", with_tests=True)
        self.assertEqual(2, len(messages), messages)
        self.assertEqual("業務ルールに対応するテストがありません: // OP-WRK-011: 勤務日の古い順に並べる", messages[0])
        self.assertIn("テストに書かれた業務ルールが設計書にありません", messages[1])

    def test_error_code_must_appear_in_the_test(self) -> None:
        sentence = "// OP-WRK-002: 明細の条件は登録と同じ → WRK-E001、WRK-E003、WRK-E005、WRK-E006"
        with tempfile.TemporaryDirectory() as temp_dir:
            path = Path(temp_dir) / "SampleTest.cs"
            path.write_text(f'    {sentence}\n    [Fact]\n    public void A()\n    {{\n        Check("WRK-E001", "WRK-E003", "WRK-E005");\n    }}\n', encoding="utf-8")
            messages = [issue.message for issue in check_tests(load_docs(DOCS_ROOT)[0], Path(temp_dir)) if issue.path == path]
            self.assertEqual([f"テストが業務ルールのエラーコードを確かめていません(WRK-E006): 1 行目: {sentence}"], messages)
            # [Theory] の前に書いたコメントには、すべての InlineData が対応する
            codes = "".join(f'    [InlineData("WRK-E00{n}")]\n' for n in (1, 3, 5, 6))
            path.write_text(f"    {sentence}\n    [Theory]\n{codes}    public void A(string code)\n    {{\n    }}\n", encoding="utf-8")
            self.assertEqual([], [issue for issue in check_tests(load_docs(DOCS_ROOT)[0], Path(temp_dir)) if issue.path == path])

    def test_rules_are_optional_without_the_setting(self) -> None:
        rule = "- 勤務日の新しい順に並べる\n"
        self.assertEqual([], self._messages("aggregates/AGG-WRK-002_勤務実績.md", rule, rule + "- 10 件ずつ表示する\n", with_tests=True))
        messages = self._messages(f"aggregates/{AGG1}", "rule-tests: required", "rule-tests: yes", with_tests=True)
        self.assertEqual(["front matter の rule-tests に書けるのは required だけです: yes"], messages)


class SharedRulesTest(unittest.TestCase):
    """勤務予定と勤務実績に共通の決まり(ssot/work-common.md)の展開と、書き写しの検査。"""

    _messages = CommonUpdateTest._messages

    def test_problems_are_reported(self) -> None:
        agg = f"aggregates/{AGG1}"
        rules = "<!-- ssot:begin COM-WRK-001#業務ルール -->"
        for name, old, new, expected in (
            ("work-common.md", "どの勤務も登録・変更・閲覧できない", "どの勤務も登録できない", "展開が最新ではありません"),
            ("work-common.md", "AGG-WRK-002]", "AGG-WRK-009]", "applies に書かれた塊がありません: AGG-WRK-009"),
            ("work-common.md", "AGG-WRK-002]", "]", "参照先が見つかりません: COM-WRK-001#用語"),
            ("work-common.md", "[AGG-WRK-001, AGG-WRK-002]", "", "applies に、対象の塊の ID を書いてください"),
            ("work-common.md", "本人の勤務だけを登録", "API で本人の勤務だけを登録", "方式に依存する用語"),
            ("work-common.md", "#### 実装への注記", "#### 状態遷移\n- 状態は 2 つ\n\n#### 実装への注記", "「状態遷移」の節に、共通の決まりを展開してください: COM-WRK-001#状態遷移"),
            (agg, rules, "<!-- ssot:begin COM-WRK-001#権限 -->", "「業務ルール」の節に、共通の決まりを展開してください: COM-WRK-001#業務ルール"),
            (agg, rules, "- 明細がなくても登録できる(確定はできない)\n" + rules, "共通の決まりと同じ内容が書かれています"),
            # 「勤務」を「予定」に言い換えた行も、書き写しとみなす
            (agg, rules, "- 退職日より後の勤務日は登録できない。退職日までの予定は、退職日を過ぎた後でも登録できる\n" + rules, "共通の決まりと同じ内容が書かれています"),
            (agg, "| 下書き | 登録した後の", "| 本人 | 別の意味 |\n| 下書き | 登録した後の", "共通の決まりと同じ内容が書かれています。マーカーの外の行を削除してください: | 本人 |"),
        ):
            with self.subTest(f"{name} {new}"):
                messages = self._messages(name, old, new)
                self.assertTrue(any(expected in message for message in messages), messages)

    def test_expand_reaches_screens_and_agreements_at_once(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            docs_root = Path(temp_dir) / "design"
            shutil.copytree(DOCS_ROOT, docs_root)
            common = docs_root / "ssot" / "work-common.md"
            common.write_text(common.read_text(encoding="utf-8").replace("明細がなくても登録できる", "明細は後からでも書ける", 1), encoding="utf-8")
            self.assertEqual(0, docsync_main(["expand", "--docs", str(docs_root)]))
            self.assertEqual(0, docsync_main(["expand", "--check", "--docs", str(docs_root)]))
            self.assertEqual([], check_docs(*load_docs(docs_root)))
            for name in ("SCR-WRK-010", "SCR-WRK-110", "AGR-WRK-001", "AGR-WRK-002"):
                text = next(docs_root.rglob(f"{name}_*.md")).read_text(encoding="utf-8")
                self.assertIn("明細は後からでも書ける", text)
                self.assertNotIn("ssot:begin COM-WRK", text)


class DecisionCoverageTest(unittest.TestCase):
    """判定表の条件の組の漏れと重複。"""

    def _messages(self, name: str, old: str = "", new: str = "") -> list[str]:
        text = next(DOCS_ROOT.rglob(f"{name}_*.md")).read_text(encoding="utf-8")
        self.assertIn(old, text)
        return check_decision_coverage(text.replace(old, new, 1))

    def test_sample_has_no_gap_or_overlap(self) -> None:
        self.assertEqual([], self._messages("AGG-WRK-001"))
        self.assertEqual([], self._messages("AGG-WRK-002"))

    def test_gap_and_overlap_are_reported(self) -> None:
        schedule, actual = "AGG-WRK-001", "AGG-WRK-002"
        cases = [
            (schedule, "| 下書き | N | 不可 | WRK-E012 |\n", "", "当てはまる行がない条件があります: DT-WRK-002 状態=下書き、明細が1件以上ある=N"),
            # 片方の値がすべて消えても、Y / N と あり / なし は組とみなす
            (schedule, "| N | - | - | - | - | - | - | 不可 | WRK-E001 |\n", "", "DT-WRK-001 開始が終了より前=N、"),
            (actual, "| 予定外・超過・不足 | 200文字以内 | 可 |", "| 予定外・不足 | 200文字以内 | 可 |", "差異区分=超過、理由=200文字以内"),
            (actual, "| 予定外・超過・不足 | なし |", "| 予定外・超過 | なし |", "差異区分=不足"),
            (schedule, "| 確定 | Y | 不可 | WRK-E014 |", "| 確定 | - | 不可 | WRK-E014 |", "結果の異なる行が当てはまります: DT-WRK-003 「確定 | N | 可 | -」"),
            (schedule, "| 下書き | - | 不可 | WRK-E015 |\n", "| 下書き | - | 不可 | WRK-E015 |\n| 下書き | Y | 不可 | WRK-E015 |\n", "同じ条件に複数の行が当てはまります: DT-WRK-003"),
            (schedule, "| 下書き | - | 不可 | WRK-E015 |", "| 取消 | - | 不可 | WRK-E015 |", "状態 の定義にありません: DT-WRK-003 取消"),
        ]
        for name, old, new, expected in cases:
            with self.subTest(expected):
                messages = self._messages(name, old, new)
                self.assertTrue(any(expected in message for message in messages), messages)

    def test_new_state_requires_rows(self) -> None:
        state = "| 確定 | Confirmed | Confirmed |\n"
        messages = self._messages("AGG-WRK-001", state, state + "| 取消 | Cancelled | Cancelled |\n")
        self.assertEqual({"DT-WRK-002", "DT-WRK-003"}, {m.split(": ")[1].split(" ")[0] for m in messages})

    def test_many_gaps_are_summarized(self) -> None:
        row = "| Y | Y | Y | Y | Y | 可 |"
        text = f"**DT-ABC-001 例**\n\n| a | b | c | d | e | 結果 |\n|---|---|---|---|---|---|\n{row}\n"
        messages = check_decision_coverage(text)
        self.assertEqual(6, len(messages))
        self.assertIn("ほかに 26 件", messages[-1])


class InvariantTest(unittest.TestCase):
    """不変条件(INV-xxx)の書式・参照と、テストとの照合。"""

    SENTENCE = "実績が参照する予定は、確定している"

    def _messages(self, doc_name: str, doc_old: str, doc_new: str, test_old: str = "", test_new: str = "") -> list[str]:
        with tempfile.TemporaryDirectory() as temp_dir:
            docs_root = Path(temp_dir) / "design"
            test_root = Path(temp_dir) / "tests"
            shutil.copytree(DOCS_ROOT, docs_root)
            shutil.copytree(CodeAlignmentTest.TESTS / "EmployeeTest", test_root / "EmployeeTest")
            shutil.copytree(CodeAlignmentTest.TESTS / "WorkActualTest", test_root / "WorkActualTest")
            shutil.copytree(CodeAlignmentTest.TESTS / "WorkScheduleTest", test_root / "WorkScheduleTest")
            document = next(docs_root.rglob(f"{doc_name}_*.md"))
            for path, old, new in (
                (document, doc_old, doc_new),
                (next(test_root.rglob("WorkActualInvariantTest.cs")), test_old, test_new),
            ):
                text = path.read_text(encoding="utf-8")
                self.assertIn(old, text)
                path.write_text(text.replace(old, new), encoding="utf-8")
            aggregates, screens = load_docs(docs_root)
            return [i.message for i in [*check_docs(aggregates, screens), *check_tests(aggregates, test_root)]]

    def test_sample_is_aligned(self) -> None:
        self.assertEqual([], self._messages("AGG-WRK-002", "", ""))

    def test_format_duplicate_and_unknown_reference(self) -> None:
        line = f"- INV-WRK-001: {self.SENTENCE}\n"
        for name, old, new, expected in (
            ("AGG-WRK-002", line, line + "- 番号のない条件\n", "の形で書いてください: - 番号のない条件"),
            ("AGG-WRK-002", line, line + line, "ID が重複しています: INV-WRK-001"),
            ("AGG-WRK-001", "INV-WRK-001", "INV-WRK-099", "定義されていない不変条件を参照しています: INV-WRK-099"),
        ):
            with self.subTest(expected):
                messages = self._messages(name, old, new)
                self.assertEqual(1, len(messages), messages)
                self.assertIn(expected, messages[0])

    def test_invariants_need_running_tests(self) -> None:
        line = f"- INV-WRK-001: {self.SENTENCE}\n"
        added = self._messages("AGG-WRK-002", line, line + "- INV-WRK-099: 新しい条件\n")
        self.assertEqual(["不変条件に対応するテストがありません: // INV-WRK-099: 新しい条件"], added)
        changed = self._messages("AGG-WRK-002", self.SENTENCE, "別の条件")
        self.assertIn("不変条件に対応するテストがありません: // INV-WRK-001: 別の条件", changed)
        self.assertTrue(any("テストに書かれた不変条件が設計書にありません" in m for m in changed), changed)
        skipped = self._messages("AGG-WRK-002", "", "", "    [Fact]", '    [Fact(Skip = "あとで")]')
        self.assertEqual(2, len(skipped), skipped)
        self.assertTrue(all("不変条件のテストがスキップされています" in m for m in skipped), skipped)


class GenerateTest(unittest.TestCase):
    """設計書の表からの C# 定数の生成。"""

    ROOT_NAMESPACE = "AspNetCoreSample.WebApi"
    CODE_ROOT = REPO_ROOT / "src" / "AspNetCoreSample.WebApi"

    def _generate_args(self, code_root: Path, docs_root: Path = DOCS_ROOT, check: bool = False) -> list[str]:
        args = ["generate", "--docs", str(docs_root), "--code-root", str(code_root), "--root-namespace", self.ROOT_NAMESPACE]
        return [*args, "--check"] if check else args

    def test_committed_files_match_generated(self) -> None:
        aggregates, _ = load_docs(DOCS_ROOT)
        files, issues = generated_files(aggregates, self.CODE_ROOT, self.ROOT_NAMESPACE)
        self.assertEqual([], issues)
        self.assertEqual(9, len(files))  # 勤務予定・勤務実績 × エラー・状態・権限 + 勤務実績の差異区分 + 従業員のエラー・権限
        for path, content in files.items():
            self.assertEqual(content, path.read_text(encoding="utf-8"), str(path))
        self.assertEqual(0, docsync_main(self._generate_args(self.CODE_ROOT, check=True)))

    def test_generated_content(self) -> None:
        aggregates, _ = load_docs(DOCS_ROOT)
        files, _ = generated_files(aggregates, self.CODE_ROOT, self.ROOT_NAMESPACE)
        errors = next(c for p, c in files.items() if p.name == "WorkScheduleErrors.cs")
        self.assertIn("namespace AspNetCoreSample.WebApi.Features.WorkSchedules;", errors)
        self.assertIn('public const string StartMustBeBeforeEnd = "WRK-E001";', errors)
        self.assertIn('public const string AlreadyConfirmedMessage = "既に確定済みです";', errors)
        self.assertIn("<auto-generated>", errors)
        status = next(c for p, c in files.items() if p.name == "WorkActualStatus.cs")
        self.assertIn("/// <summary>入力中</summary>", status)
        self.assertIn('public const string InProgress = "InProgress";', status)

    def test_typescript_is_generated_for_aggregates_with_screens(self) -> None:
        ts_dir = REPO_ROOT / "src" / "NuxtSample" / "app" / "constants" / "generated"
        aggregates, screens = load_docs(DOCS_ROOT)
        files, _ = generated_files(aggregates, self.CODE_ROOT, self.ROOT_NAMESPACE, None, ts_dir, screens)
        generated = {path.name: content for path, content in files.items() if path.suffix == ".ts"}
        self.assertEqual({"Employee.ts", "WorkSchedule.ts", "WorkActual.ts"}, set(generated))
        # 画面設計書のない塊の定数は生成しない
        schedule_only = [s for s in screens if s.meta["id"].startswith("SCR-WRK-01")]
        files, _ = generated_files(aggregates, self.CODE_ROOT, self.ROOT_NAMESPACE, None, ts_dir, schedule_only)
        self.assertEqual(["WorkSchedule.ts"], [path.name for path in files if path.suffix == ".ts"])
        content = generated["WorkSchedule.ts"]
        self.assertEqual(content, (ts_dir / "WorkSchedule.ts").read_text(encoding="utf-8"))
        self.assertIn('  Draft: "Draft",', content)
        self.assertIn('  [WorkScheduleStatus.Draft]: "下書き",', content)
        self.assertIn('  ConcurrencyConflict: "WRK-E011",', content)
        self.assertIn('  AllEmployees: "WorkSchedule.AllEmployees",', content)
        self.assertNotIn("他のユーザーにより更新されています", content)

    def test_typescript_includes_value_sets(self) -> None:
        aggregates, _ = load_docs(DOCS_ROOT)
        content = render_typescript(next(a for a in aggregates if a.id == "AGG-WRK-002"), "WorkActual")
        self.assertIn("export const WorkActualDifferenceType = {", content)
        self.assertIn("export const WorkActualDifferenceTypeLabels: Record<WorkActualDifferenceType, string> = {", content)

    def test_hand_edit_is_detected_and_regenerated(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            code_root = Path(temp_dir) / "code"
            shutil.copytree(self.CODE_ROOT / "Features", code_root / "Features")
            self.assertEqual(0, docsync_main(self._generate_args(code_root, check=True)))
            errors = next((code_root / "Features").rglob("WorkScheduleErrors.cs"))
            errors.write_text(errors.read_text(encoding="utf-8").replace("従業員が存在しません", "社員が存在しません"), encoding="utf-8")
            self.assertEqual(1, docsync_main(self._generate_args(code_root, check=True)))
            self.assertEqual(0, docsync_main(self._generate_args(code_root)))
            self.assertEqual(0, docsync_main(self._generate_args(code_root, check=True)))

    def test_missing_file_is_created(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            code_root = Path(temp_dir) / "code"
            self.assertEqual(1, docsync_main(self._generate_args(code_root, check=True)))
            self.assertEqual(0, docsync_main(self._generate_args(code_root)))
            self.assertTrue((code_root / "Features" / "WorkActuals" / "Shared" / "WorkActualErrors.cs").is_file())


class DefinitionTableTest(unittest.TestCase):
    """エラーコード・状態の定義表(生成元)の検査。"""

    def _messages(self, old: str, new: str, name: str = f"aggregates/{AGG1}") -> list[str]:
        with tempfile.TemporaryDirectory() as temp_dir:
            docs_root = Path(temp_dir) / "design"
            shutil.copytree(DOCS_ROOT, docs_root)
            path = docs_root / "ssot" / name
            text = path.read_text(encoding="utf-8")
            self.assertIn(old, text)
            path.write_text(text.replace(old, new, 1), encoding="utf-8")
            aggregates, screens = load_docs(docs_root)
            return [issue.message for issue in check_docs(aggregates, screens)]

    def test_sample_definitions_are_valid(self) -> None:
        aggregates, screens = load_docs(DOCS_ROOT)
        self.assertEqual([], [str(i) for i in check_docs(aggregates, screens)])

    def test_undefined_error_code_is_reported(self) -> None:
        messages = self._messages("| WRK-E013 | AlreadyConfirmed | 既に確定済みです |\n", "", "errors.md")
        self.assertTrue(any("エラーコードの一覧にありません" in m and "WRK-E013" in m for m in messages))

    def test_duplicate_code_and_identifier_are_reported(self) -> None:
        messages = self._messages("| WRK-E002 | DuplicatedSchedule |", "| WRK-E001 | StartMustBeBeforeEnd |", "errors.md")
        self.assertTrue(any("エラーコードの定義が重複しています: WRK-E001" in m for m in messages))
        self.assertTrue(any("エラーの識別子が重複しています: StartMustBeBeforeEnd" in m for m in messages))

    def test_invalid_identifier_is_reported(self) -> None:
        messages = self._messages("| WRK-E002 | DuplicatedSchedule |", "| WRK-E002 | duplicated_schedule |", "errors.md")
        self.assertTrue(any("PascalCase ではありません" in m and "WRK-E002" in m for m in messages))

    def test_error_list_problems_are_reported(self) -> None:
        row = "| WRK-E013 | AlreadyConfirmed | 既に確定済みです |\n"
        rule = "確定した予定は変更できない → WRK-E010"
        for name, old, new, expected in (
            ("errors.md", row, row + "| WRK-E099 | Unused | 使わない |\n", ["エラーになる条件が業務ルールに書かれていません: AGG-WRK-001 WRK-E099"]),
            (f"aggregates/{AGG1}", rule, "確定した予定は変更できない", ["エラーになる条件が業務ルールに書かれていません: AGG-WRK-001 WRK-E010"]),
            ("errors.md", "## AGG-WRK-001 勤務予定", "## AGG-WRK-009 勤務予定", ["塊の節(## AGG-xxx-nnn 名前)に書かれていないエラーコードです: WRK-E001"]),
            # 別の塊の節にも同じコードがある
            ("errors.md", "| WRK-E101 | StartMustBeBeforeEnd |", "| WRK-E001 | StartMustBeBeforeEnd |", ["エラーコードの定義が重複しています: WRK-E001"]),
            ("errors.md", "| AlreadyConfirmed | 既に確定済みです |", "| AlreadyConfirmed | |", ["メッセージが空です: WRK-E013"]),
            (f"aggregates/{AGG1}", "- 判定: DT-WRK-002\n", "- 判定: DT-WRK-002\n\n| コード | 識別子 | メッセージ |\n|---|---|---|\n" + row, ["塊の設計書ではなく errors.md に書いてください"]),
        ):
            with self.subTest(expected):
                messages = self._messages(old, new, name)
                for text in expected:
                    self.assertTrue(any(text in message for message in messages), messages)

    def test_tooltips_are_generated(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            docs_root = Path(temp_dir) / "design"
            shutil.copytree(DOCS_ROOT, docs_root)
            tooltips = docs_root / "ssot" / "errors.abbr.txt"
            self.assertIn("*[WRK-E013]: 既に確定済みです\n", tooltips.read_text(encoding="utf-8"))
            errors = docs_root / "ssot" / "errors.md"
            errors.write_text(errors.read_text(encoding="utf-8").replace("| 既に確定済みです |", "| 確定済みです |", 1), encoding="utf-8")
            self.assertEqual(1, docsync_main(["expand", "--check", "--docs", str(docs_root)]))
            self.assertEqual(0, docsync_main(["expand", "--docs", str(docs_root)]))
            self.assertIn("*[WRK-E013]: 確定済みです\n", tooltips.read_text(encoding="utf-8"))

    def test_state_table_must_match_diagram(self) -> None:
        messages = self._messages("| 確定 | Confirmed | Confirmed |", "| 承認済み | Approved | Approved |")
        self.assertTrue(any("状態遷移図の状態が状態の表にありません: 確定" in m for m in messages))
        self.assertTrue(any("状態の表の状態が状態遷移図にありません: 承認済み" in m for m in messages))

    def test_transitions_must_match_operations(self) -> None:
        confirm = "    下書き --> 確定: OP-WRK-003 確定\n"
        for new, expected in (
            ("", "データを更新する操作が状態遷移図にありません: OP-WRK-003"),
            ("    下書き --> 確定: OP-WRK-003 承認\n", "操作の見出しと一致しません: 下書き --> 確定: OP-WRK-003 承認"),
            ("    下書き --> 確定: OP-WRK-099 確定\n", "操作の見出しと一致しません: 下書き --> 確定: OP-WRK-099 確定"),
            ("    下書き --> 下書き: OP-WRK-003 確定\n", "OP-WRK-003 の遷移先が状態遷移図(下書き)とデータ更新仕様(確定)で異なります"),
            (confirm * 2, "同じ状態と操作の遷移が重複しています: 下書き, OP-WRK-003"),
        ):
            with self.subTest(expected):
                messages = self._messages(confirm, new)
                self.assertTrue(any(expected in m for m in messages), messages)


class PolicyTest(unittest.TestCase):
    """権限の表からの生成と、エンドポイントとの照合。"""

    ROW = "| `WorkSchedule.Register` | Register | OP-WRK-001 | admin, user |"
    CODE_ROOT = REPO_ROOT / "src" / "AspNetCoreSample.WebApi"
    SEED_DIRS = [
        REPO_ROOT / ".devcontainer" / "docker" / "volumes" / "postgresql" / "initdb.d",
        REPO_ROOT / "tests" / "testcontainer" / "migrate",
    ]

    def _load(self, row: str):
        with tempfile.TemporaryDirectory() as temp_dir:
            docs_root = Path(temp_dir) / "design"
            shutil.copytree(DOCS_ROOT, docs_root)
            path = docs_root / "ssot" / "aggregates" / AGG1
            text = path.read_text(encoding="utf-8")
            self.assertIn(self.ROW, text)
            path.write_text(text.replace(self.ROW, row, 1), encoding="utf-8")
            return load_docs(docs_root)[0]

    def _endpoint_messages(self, old: str, new: str) -> list[str]:
        with tempfile.TemporaryDirectory() as temp_dir:
            code_root = Path(temp_dir) / "code"
            shutil.copytree(self.CODE_ROOT / "Features", code_root / "Features")
            path = next(code_root.rglob("WorkSchedulesEndpoints.cs"))
            text = path.read_text(encoding="utf-8")
            self.assertIn(old, text)
            path.write_text(text.replace(old, new, 1), encoding="utf-8")
            return [i.message for i in check_code_root(load_docs(DOCS_ROOT)[0], code_root)]

    def test_committed_seed_matches_generated(self) -> None:
        files, issues = generated_files(load_docs(DOCS_ROOT)[0], self.CODE_ROOT, "X", self.SEED_DIRS)
        self.assertEqual([], issues)
        seeds = {p: c for p, c in files.items() if p.suffix == ".sql"}
        self.assertEqual(2, len(seeds))
        for path, content in seeds.items():
            self.assertEqual(content, path.read_text(encoding="utf-8"), str(path))
            self.assertIn("('WorkSchedule.Register', 'admin'),\n('WorkSchedule.Register', 'user'),\n", content)

    def test_removed_policy_leaves_no_grant(self) -> None:
        files, _ = generated_files(self._load(""), self.CODE_ROOT, "X", [Path("seed")])
        self.assertNotIn("WorkSchedule.Register", files[Path("seed") / "102_policies.generated.sql"])

    def test_invalid_table_is_reported_and_not_generated(self) -> None:
        cases = {
            self.ROW.replace("admin", "ad'min"): "ロール名に使えない文字があります",
            self.ROW.replace("admin, user", ""): "ポリシーのロールが空です",
            self.ROW.replace("OP-WRK-001", "OP-WRK-999"): "対象操作がこの塊にありません",
            self.ROW.replace("OP-WRK-001", "OP-WRK-002"): "OP-WRK-002 の業務ルールか実装への注記に、事前条件のポリシー",
            self.ROW.replace("| Register |", "| register |"): "PascalCase ではありません",
            self.ROW + "\n" + self.ROW: "ポリシーの定義が重複しています",
        }
        for row, expected in cases.items():
            with self.subTest(expected):
                aggregates = self._load(row)
                self.assertTrue(any(expected in i.message for i in check_docs(aggregates, [])))
                self.assertEqual({}, generated_files(aggregates, self.CODE_ROOT, "X", [Path("seed")])[0])

    def test_endpoint_policy_mismatch_is_reported(self) -> None:
        required = ".RequireAuthorization(WorkSchedulePolicies.Register)"
        change = '.WithName("WorkSchedules_Change")'
        cases = [
            (required, "", "OP-WRK-001"),
            (required, '.RequireAuthorization("WorkSchedule.Register")', "OP-WRK-001"),
            (change, change + required, "OP-WRK-002"),
            (".RequireAuthorization()", required, "OP-WRK-011"),
        ]
        for old, new, operation_id in cases:
            with self.subTest(new=new, operation_id=operation_id):
                messages = self._endpoint_messages(old, new)
                self.assertTrue(any(f"操作 {operation_id} の権限ポリシーが" in m for m in messages), messages)

    def test_all_employees_policy_mismatch_is_reported(self) -> None:
        constant = "WorkSchedulePolicies.AllEmployees"
        row = "| `WorkSchedule.AllEmployees` | AllEmployees | OP-WRK-001, OP-WRK-002, OP-WRK-010, OP-WRK-011 | admin |"
        self.assertIn(row, (DOCS_ROOT / "ssot" / "aggregates" / AGG1).read_text(encoding="utf-8"))
        resolve = f"await scopes.ResolveAsync(user, {constant}, cancellationToken)"
        messages = self._endpoint_messages(f"ExecuteAsync(id, {resolve}", "ExecuteAsync(id, EmployeeScope.All")
        self.assertEqual([f"操作 OP-WRK-010 の対象の範囲を決めるポリシー {constant} が、設計書にあり、コードにありません"], messages)
        messages = self._endpoint_messages(
            "await handler.HandleAsync(new ConfirmWorkScheduleCommand(", f"_ = {resolve}; await handler.HandleAsync(new ConfirmWorkScheduleCommand("
        )
        self.assertEqual([f"操作 OP-WRK-003 の対象の範囲を決めるポリシー {constant} が、コードにあり、設計書にありません"], messages)

    def test_unreadable_endpoint_is_reported(self) -> None:
        messages = self._endpoint_messages('group.MapPost("/", Register)', 'group.MapPost("/", (HttpContext c) => c)')
        self.assertTrue(any("操作 OP-WRK-001 のエンドポイントの登録" in m for m in messages), messages)


class ValueSetTest(unittest.TestCase):
    """値の集合(差異区分)の表からの生成と、判定表との照合。"""

    def _load(self, old: str, new: str):
        with tempfile.TemporaryDirectory() as temp_dir:
            docs_root = Path(temp_dir) / "design"
            shutil.copytree(DOCS_ROOT, docs_root)
            path = next(docs_root.rglob("AGG-WRK-002*.md"))
            text = path.read_text(encoding="utf-8")
            self.assertIn(old, text)
            path.write_text(text.replace(old, new, 1), encoding="utf-8")
            return load_docs(docs_root)[0]

    def test_generated_content(self) -> None:
        files, _ = generated_files(load_docs(DOCS_ROOT)[0], Path("code"), "X")
        content = next(c for p, c in files.items() if p.name == "WorkActualDifferenceType.cs")
        self.assertIn("/// <summary>不足</summary>\n    public const string Insufficient = \"Insufficient\";", content)

    def test_mismatch_is_reported(self) -> None:
        row = "| 超過 | Over | Over |\n"
        cases = [
            (row, "", "判定表の値が値の集合 差異区分 の表にありません: 超過"),
            (row, row + "| 休日 | Holiday | Holiday |\n", "値がどの判定表にもありません: 休日"),
            (row, "| 超過 | over | Over |\n", "PascalCase ではありません"),
            (row, "| 超過 | Over | None |\n", "DB 保存値が空か重複しています"),
            ("| 差異区分 | 識別子 |", "| 区分 | 識別子 |", "差異区分 の表がありません"),
            ("### DifferenceType", "### Status", "型名に使えません"),
        ]
        for old, new, expected in cases:
            with self.subTest(expected):
                messages = [i.message for i in check_docs(self._load(old, new), [])]
                self.assertTrue(any(expected in m for m in messages), messages)


class ApiListTest(unittest.TestCase):
    """OpenAPI 定義からの API 一覧の生成と、文書の API のパスの照合。"""

    OPENAPI = REPO_ROOT / "src" / "AspNetCoreSample.WebApi" / "OpenAPI" / "swagger.json"
    DOC = Path("doc.md")

    def _main(self, docs_root: Path, *extra: str) -> int:
        return docsync_main(["api-list", "--openapi", str(self.OPENAPI), "--docs-root", str(docs_root), *extra])

    def test_committed_docs_are_up_to_date(self) -> None:
        self.assertEqual(0, self._main(REPO_ROOT / "docs", "--check"))

    def test_list_shows_authentication_and_policy(self) -> None:
        text = "<!-- api-list:begin -->\n古い内容\n<!-- api-list:end -->\n"
        content, issues, _ = expand_api_lists(self.DOC, text, load_operations(self.OPENAPI))
        self.assertEqual([], issues)
        self.assertNotIn("古い内容", content)
        self.assertIn("| POST | `/api/work-schedules` | OP-WRK-001 登録 | 要（ポリシー `WorkSchedule.Register`） |", content)
        self.assertIn("| GET | `/api/work-schedules` | OP-WRK-011 一覧取得 | 要 |", content)
        self.assertRegex(content, r"`/api/Token/Auth` \| [^|]+ \| 不要 \|")

    def test_tag_limits_the_list_and_bad_markers_are_reported(self) -> None:
        operations = load_operations(self.OPENAPI)
        content, _, _ = expand_api_lists(self.DOC, "<!-- api-list:begin Token -->\n<!-- api-list:end -->\n", operations)
        self.assertIn("/api/Token/Auth", content)
        self.assertNotIn("/api/TokenTest", content)
        for text, expected in (("<!-- api-list:begin Nope -->\n<!-- api-list:end -->\n", "タグが"), ("<!-- api-list:begin -->\n本文\n", "終わりが")):
            content, issues, _ = expand_api_lists(self.DOC, text, operations)
            self.assertIn(expected, issues[0].message)
            self.assertEqual(text, content)

    def test_api_paths_in_docs_are_checked(self) -> None:
        operations = load_operations(self.OPENAPI)
        valid = ["`/api/Token`", "`/api/Token/*`", "POST /api/Token/Auth", "[概要](../api/overview.md)", "GET /api/work-schedules/{id}"]
        invalid = ["`/api/Token/auth`", "GET /api/Token/Auth", "POST /api/Token", "`/api/Tok`", "PUT /api/DbAccess/{id}"]
        for line in valid:
            with self.subTest(line):
                self.assertEqual([], check_api_paths(self.DOC, line, operations))
        for line in invalid:
            with self.subTest(line):
                self.assertEqual(1, len(check_api_paths(self.DOC, line, operations)))

    def test_stale_list_and_missing_list_are_reported(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            path = Path(temp_dir) / "a.md"
            path.write_text("# A\n", encoding="utf-8")
            self.assertEqual(1, self._main(Path(temp_dir)))
            path.write_text("<!-- api-list:begin -->\n<!-- api-list:end -->\n", encoding="utf-8")
            self.assertEqual(1, self._main(Path(temp_dir), "--check"))
            self.assertEqual(0, self._main(Path(temp_dir)))
            self.assertEqual(0, self._main(Path(temp_dir), "--check"))


class IdentifierTest(unittest.TestCase):
    """文書に書かれたコードの識別子とパスの照合。"""

    INDEX = build_index({
        "src/App/Endpoints/TokenEndpoints.cs": "class TokenEndpoints { void MapTokenEndpoints() {} }",
        "src/App/app/page.vue": "",
        "docs/old.md": "`RemovedService`",
        "tools/docsync/tests/test_docsync.py": "FixtureOnlyName",
    })

    def _messages(self, text: str) -> list[str]:
        return [issue.message for issue in check_identifiers(Path("doc.md"), text, self.INDEX)]

    def test_committed_docs_match_the_source(self) -> None:
        targets = [str(REPO_ROOT / name) for name in ("docs", "AGENTS.md", "README.md")]
        self.assertEqual(0, docsync_main(["identifiers", *targets]))

    def test_existing_names_and_formats_are_accepted(self) -> None:
        for line in (
            "`TokenEndpoints` と `app.MapTokenEndpoints()`",
            "`src/App/Endpoints/` と `Endpoints/TokenEndpoints.cs`",
            "`dotnet test src/App`",
            "`src/**` と `app/**/*.{ts,vue}` と `*.cs`",
            "`<機能>EndpointsTest` と `Features/<code>/Foo.cs` と `docs/AGG-xxx-nnn_名前.md`",
            "`/OldPage` と `https://OldSite.example.com/a.cs` と `azure/webapps-deploy@v2`",
            "バッククォートのない RemovedService",
            "```csharp\n// `RemovedService`\n```",
        ):
            with self.subTest(line):
                self.assertEqual([], self._messages(line))

    def test_missing_names_are_reported(self) -> None:
        for line, name in (
            ("`RemovedService`", "RemovedService"),
            ("`FixtureOnlyName`", "FixtureOnlyName"),
            ("`IOptions<RemovedOptions>`", "RemovedOptions"),
            ("`src/Removed/`", "src/Removed/"),
            ("`dotnet run --project src/Removed`", "src/Removed"),
            ("`RemovedEndpoints.cs`", "RemovedEndpoints.cs"),
            ("`src/App/*.sh`", "src/App/*.sh"),
            ("```text\n```\n`RemovedService`", "RemovedService"),
        ):
            with self.subTest(line):
                self.assertTrue(any(m.endswith(": " + name) for m in self._messages(line)))

    def test_ignore_marker_excludes_names_and_must_be_used(self) -> None:
        marker = "<!-- identifiers:ignore TestServer bin/app.js -->\n"
        self.assertEqual([], self._messages(marker + "`TestServer` と `bin/app.js`"))
        self.assertEqual(["1 行目の identifiers:ignore は不要です: bin/app.js"], self._messages(marker + "`TestServer`"))


class SchemaTest(unittest.TestCase):
    """DDL・EF モデル・文書の列の照合。実物を一時フォルダに写し、1 か所だけ壊す。"""

    SOURCES = {
        "ddl": REPO_ROOT / ".devcontainer/docker/volumes/postgresql/initdb.d/001_create_tables.sql",
        "models": REPO_ROOT / "src/AspNetCoreSample.DataModel/Models",
        "doc": REPO_ROOT / "docs/projects/datamodel.md",
    }

    def _issues(self, source: str | None = None, old: str = "", new: str = "", file: str = "") -> list[str]:
        with tempfile.TemporaryDirectory() as temp_dir:
            paths = {name: Path(temp_dir) / name for name in self.SOURCES}
            for name, original in self.SOURCES.items():
                (shutil.copytree if original.is_dir() else shutil.copy)(original, paths[name])
            if source:
                target = paths[source] / file if file else paths[source]
                text = target.read_text(encoding="utf-8")
                self.assertIn(old, text)
                target.write_text(text.replace(old, new, 1), encoding="utf-8")
            issues, tables = check_schema(paths["ddl"], paths["models"], paths["doc"])
            self.assertGreater(tables, 0)
            return [issue.message for issue in issues]

    def test_committed_schema_is_consistent(self) -> None:
        self.assertEqual([], self._issues())

    def test_differences_are_reported(self) -> None:
        context = "SampleContext.cs"
        cases = (
            ("ddl", "  , reason varchar(200)\n", "", "", "EF モデルの列がDDL にありません: work_actual.reason"),
            ("ddl", "work_actual_uk1\n  ON work_actual(employee_id, work_date)", "work_actual_uk1\n  ON work_actual(work_date)", "", "索引 work_actual.work_actual_uk1 が"),
            ("ddl", "PRIMARY KEY (id,charid)", "PRIMARY KEY (id)", "", "multi_table の主キー が"),
            ("ddl", "CREATE TABLE employee (", "CREATE TABLE staff (", "", "EF モデルのテーブルがDDL にありません: employee"),
            ("ddl", "COLUMN work_actual.reason IS '理由'", "COLUMN work_actual.reason IS '備考'", "", "work_actual.reason が"),
            ("models", "public string? Reason", "public string Reason", "WorkActual.cs", "work_actual.reason が"),
            ("models", ".HasMaxLength(200)", ".HasMaxLength(100)", context, "work_actual.reason が"),
            ("models", '"work_actual_uk1").IsUnique()', '"work_actual_uk1")', context, "で異なります: UNIQUE employee_id, work_date / employee_id, work_date"),
            ("doc", "| `TargetInt` | `int?` |", "| `TargetInt` | `int` |", "", "TargetInt の型が"),
            ("doc", "| `Charid` |", "| `CharId` |", "", "文書の列がエンティティにありません: MultiTable.CharId"),
            ("doc", "### SampleTable", "### OldTable", "", "見出しがエンティティではありません: OldTable"),
        )
        for source, old, new, file, expected in cases:
            with self.subTest(source=source, old=old):
                messages = self._issues(source, old, new, file)
                self.assertTrue(any(expected in message for message in messages), messages)

    def test_unsupported_ddl_is_an_error(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            path = Path(temp_dir) / "a.sql"
            path.write_text("CREATE TABLE a (\n  id int NOT NULL DEFAULT 0\n) ;\n", encoding="utf-8")
            with self.assertRaises(ParseError):
                parse_ddl(path)


class AgreementTest(unittest.TestCase):
    """塊の設計書から作る、顧客との合意用の文書。"""

    def _generate(self, old: str = "", new: str = "") -> tuple[str, list[str]]:
        with tempfile.TemporaryDirectory() as temp_dir:
            docs_root = Path(temp_dir) / "design"
            shutil.copytree(DOCS_ROOT, docs_root)
            path = docs_root / "ssot" / "aggregates" / AGG1
            text = path.read_text(encoding="utf-8")
            self.assertIn(old, text)
            path.write_text(text.replace(old, new, 1), encoding="utf-8")
            files, issues = agreement_files(load_docs(docs_root)[0], docs_root)
            return "\n".join(files.values()), [message for _, message in issues]

    def test_technical_parts_are_removed(self) -> None:
        content, issues = self._generate()
        self.assertEqual([], issues)
        self.assertIsNone(re.search(r"(?:WRK|EMP)-E\d|OP-(?:WRK|EMP)|HTTP|EMPLOYEE|WORK_SCHEDULE|ROW_VERSION|`WorkSchedule|Draft|\.md", content))
        self.assertIn("| いいえ | 問わない | 問わない | 問わない | 問わない | 問わない | 問わない | 不可 | 開始時刻は終了時刻より前にしてください |", content)
        self.assertIn("    下書き --> 確定: 確定\n", content)
        self.assertIn("確定した予定は変更できない。「確定済みの予定は変更できません」と表示する", content)

    def test_problems_are_reported(self) -> None:
        cases = (
            ("- 判定: DT-WRK-001\n", "- 判定: DT-WRK-001。満たさない場合は HTTP 422\n", "技術の用語があります。「実装への注記」に移してください: OP-WRK-001 HTTP"),
            ("- 判定: DT-WRK-001\n", "- 判定: DT-WRK-001。HTTPのエラーにする\n", "技術の用語があります。「実装への注記」に移してください: OP-WRK-001 HTTP"),
            ("- 判定: DT-WRK-001\n", "- work_scheduleに保存する\n", "技術の用語があります。「実装への注記」に移してください: OP-WRK-001 work_schedule"),
            ("- 判定: DT-WRK-001\n", "- work_schedule に保存する\n", "技術の用語があります。「実装への注記」に移してください: OP-WRK-001 work_schedule"),
            ("## 用語\n", "## 言葉\n", "必要な節がありません: ## 用語"),
            ("### OP-WRK-010 詳細取得\n#### 業務ルール", "### OP-WRK-010 詳細取得\n#### 規則", "必要な節がありません: OP-WRK-010 #### 業務ルール"),
            ("## 権限\n", "## 権限について\n", "必要な節がありません: ## 権限"),
            ("## 権限\n", "## 権限について\n", "合意用の文書に出すかどうかが決まっていない節です: ## 権限について"),
            ("agreement: draft", "agreement: done", "front matter の agreement は"),
            ("agreement: draft\n", "", "元の設計書がありません"),
        )
        for old, new, expected in cases:
            with self.subTest(expected):
                messages = self._generate(old, new)[1]
                self.assertTrue(any(expected in message for message in messages), messages)

    def test_role_name_problems_are_reported(self) -> None:
        row = "| 一般の従業員 | user |\n"
        cases = (
            ("", "ロールの業務上の名前がありません。index.md の「役割」の表に追加してください: user"),
            (row + row.replace("user", "guest"), "役割が重複しています: 一般の従業員"),
            (row + row.replace("一般の", "ほかの"), "ロールが重複しています: user"),
        )
        for new, expected in cases:
            with self.subTest(expected), tempfile.TemporaryDirectory() as temp_dir:
                docs_root = Path(temp_dir) / "design"
                shutil.copytree(DOCS_ROOT, docs_root)
                index = docs_root / "index.md"
                text = index.read_text(encoding="utf-8")
                self.assertIn(row, text)
                index.write_text(text.replace(row, new, 1), encoding="utf-8")
                messages = [message for _, message in agreement_files(load_docs(docs_root)[0], docs_root)[1]]
                self.assertTrue(any(expected in message for message in messages), messages)

    def test_other_aggregates_are_referenced(self) -> None:
        files, issues = agreement_files(load_docs(DOCS_ROOT)[0], DOCS_ROOT)
        self.assertEqual([], issues)
        schedule, actual = (next(text for path, text in files.items() if path.name.startswith(prefix)) for prefix in ("AGR-WRK-001", "AGR-WRK-002"))
        self.assertIsNone(re.search(r"WRK-E\d|OP-WRK|HTTP|WORK_ACTUAL|`WorkActual|\.md", actual))
        self.assertIn("| 全従業員を対象にできる操作 | 役割 |\n|---|---|\n| 登録, 変更, 詳細取得, 一覧取得 | 管理者 |", schedule)
        self.assertIn("| 登録 | 管理者, 一般の従業員 |", schedule)
        self.assertIsNone(re.search(r"\b(?:admin|user)\b", schedule + actual, re.ASCII))
        self.assertIn("## 関係する業務\n", actual)
        self.assertIn("## 操作ごとの決まり\n\n名前が「DT-」で始まる表は、", actual)

    def test_open_items_of_other_aggregates_are_shown_only_when_mentioned(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            docs_root = Path(temp_dir) / "design"
            shutil.copytree(DOCS_ROOT, docs_root)
            schedule = docs_root / "ssot" / "aggregates" / AGG1
            schedule.write_text(with_open_item(schedule.read_text(encoding="utf-8")), encoding="utf-8")
            actual = next((docs_root / "ssot" / "aggregates").glob("AGG-WRK-002*.md"))

            def open_items(prefix: str) -> list[str]:
                files, _ = agreement_files(load_docs(docs_root)[0], docs_root)
                text = next(text for path, text in files.items() if path.name.startswith(prefix))
                return [line for line in text.splitlines() if line.startswith("| OPEN-WRK-002 |")]

            self.assertEqual(1, len(open_items("AGR-WRK-001")))
            self.assertEqual([], open_items("AGR-WRK-002"))
            text = actual.read_text(encoding="utf-8")
            actual.write_text(text.replace("#### 業務ルール\n", "#### 業務ルール\n- 決まりは未確定(OPEN-WRK-002)\n", 1), encoding="utf-8")
            self.assertEqual(1, len(open_items("AGR-WRK-002")))
            # ほかの塊の操作は、同じ名前の操作と区別できるように塊の名前を付ける
            self.assertIn("勤務予定の登録", open_items("AGR-WRK-002")[0])

    def test_stale_document_is_detected_and_fixed(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            docs_root = Path(temp_dir) / "design"
            shutil.copytree(DOCS_ROOT, docs_root)
            path = next((docs_root / "agreements").glob("*.md"))
            original = path.read_text(encoding="utf-8")
            path.write_text(original.replace("登録できる", "登録できます"), encoding="utf-8")
            self.assertEqual(1, docsync_main(["expand", "--check", "--docs", str(docs_root)]))
            self.assertEqual(0, docsync_main(["expand", "--docs", str(docs_root)]))
            self.assertEqual(original, path.read_text(encoding="utf-8"))

    def test_agreed_version_is_recorded_and_change_is_detected(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            docs_root = Path(temp_dir) / "design"
            shutil.copytree(DOCS_ROOT, docs_root)
            design = docs_root / "ssot" / "aggregates" / AGG1
            document = next((docs_root / "agreements").glob("AGR-WRK-001*.md"))
            # 実際の設計書が合意済みになっても、このテストが変わらないようにする
            original = re.sub(r"^agreement:.*$", "agreement: draft", design.read_text(encoding="utf-8"), count=1, flags=re.M)
            design.write_text(with_open_item(original), encoding="utf-8")

            def expand() -> tuple[str, str]:
                self.assertEqual(0, docsync_main(["expand", "--docs", str(docs_root)]))
                text = document.read_text(encoding="utf-8")
                return re.search(r"^- 状態: (.+)$", text, re.M).group(1), re.search(r"^- 内容の版: (v[0-9a-f]{8})$", text, re.M).group(1)

            def agree(version: str) -> int:
                return docsync_main(["agree", "AGG-WRK-001", "--version", version, "--docs", str(docs_root)])

            def edit(old: str, new: str) -> None:
                text = design.read_text(encoding="utf-8")
                self.assertIn(old, text)
                design.write_text(text.replace(old, new, 1), encoding="utf-8")

            status, version = expand()
            self.assertTrue(status.startswith("確認前"), status)
            before = design.read_text(encoding="utf-8")
            self.assertEqual(1, agree("v00000000"))
            self.assertEqual(before, design.read_text(encoding="utf-8"))

            self.assertEqual(0, agree(version))
            self.assertIn(f"\nagreement: {version}\n", design.read_text(encoding="utf-8"))
            self.assertEqual(("合意済み（「決めていただきたいこと」を除く）", version), expand())

            # 顧客に見せない節を変えても、合意は有効なまま
            edit("## 実装への注記\n", "## 実装への注記\n\n- 注記を足す\n")
            self.assertTrue(expand()[0].startswith("合意済み"))

            edit("確定した予定は変更できない → ", "確定した予定は、だれも変更できない → ")
            status, changed = expand()
            self.assertTrue(status.startswith("再合意が必要") and version in status, status)
            self.assertNotEqual(version, changed)
            self.assertEqual(1, count_states(load_docs(docs_root)[0])["changed"])
            # 前に合意した版では記録できず、新しい版で合意し直すと戻る
            self.assertEqual(1, agree(version))
            self.assertEqual(0, agree(changed))
            self.assertTrue(expand()[0].startswith("合意済み"))

            # 未確定事項がなければ、ただし書きを付けない
            design.write_text(re.sub(r"^## 未確定事項\n.*?(?=^## )", "", original, flags=re.M | re.S), encoding="utf-8")
            self.assertEqual(0, agree(expand()[1]))
            self.assertEqual("合意済み", expand()[0])

    def test_unknown_aggregate_is_rejected(self) -> None:
        self.assertEqual(1, docsync_main(["agree", "AGG-XXX-999", "--version", "v00000000"]))


class IndependenceTest(unittest.TestCase):
    """画面や API の方式に依存しない書き方。実データが通ることは test_sample_docs_are_valid で確かめる。"""

    def _words(self, body: str) -> list[str]:
        return [word for _, word in find_method_terms(body, SCREEN_ALLOWED_SECTIONS)]

    def test_terms_are_detected(self) -> None:
        cases = {
            "HTTP 403 を返す": ["HTTP", "403"],
            "HTTPのエラーにする": ["HTTP"],
            "本人以外は 403 を返す": ["403"],
            "`404` ではなく 404 エラーにする": ["404"],
            "WebApi が返すエラー": ["WebApi"],
            "Web API を呼ぶ": ["Web API"],
            "`GET /api/me/permissions` で取得する": ["GET", "/api/"],
            "Nuxt の画面": ["Nuxt"],
            "トークンが必要": ["トークン"],
        }
        for text, expected in cases.items():
            with self.subTest(text):
                self.assertEqual(expected, self._words(text))

    def test_other_words_are_not_detected(self) -> None:
        for text in ("備考は 500 文字まで", "480 分", "権限エラーにする", "| WORK_SCHEDULE | DELETE |", "### 一覧(`pages/work-schedules/index.vue`)"):
            with self.subTest(text):
                self.assertEqual([], self._words(text))

    def test_allowed_sections_and_front_matter_are_skipped(self) -> None:
        text = "---\nnote: Web API\n---\n# 画面\n## 実装\nNuxt\n### 詳細\nNuxt\n## 表示\nNuxt\n"
        self.assertEqual([(10, "Nuxt")], find_method_terms(text, SCREEN_ALLOWED_SECTIONS))

    def test_problems_are_reported(self) -> None:
        for pattern, heading, place in (("ssot/aggregates/AGG-WRK-001*.md", "## 実装への注記\n", "処理方式の文書"), ("screens/SCR-WRK-010*.md", "## レイアウト\n", "「## 実装」の節")):
            with self.subTest(pattern), tempfile.TemporaryDirectory() as temp_dir:
                docs_root = Path(temp_dir) / "design"
                shutil.copytree(DOCS_ROOT, docs_root)
                path = next(docs_root.glob(pattern))
                text = path.read_text(encoding="utf-8")
                self.assertIn(heading, text)
                path.write_text(text.replace(heading, heading + "\nHTTP 403 を返す\n", 1), encoding="utf-8")
                messages = [str(issue) for issue in check_docs(*load_docs(docs_root))]
                self.assertTrue(any("方式に依存する用語" in m and place in m and m.endswith("行目 HTTP") for m in messages), messages)


class DdlTest(unittest.TestCase):
    """ER からの DDL の生成。"""

    ER = REPO_ROOT / "er.a5er"
    FIXTURES = Path(__file__).parent / "fixtures"

    def _render(self, old: str = "", new: str = "") -> str:
        with tempfile.TemporaryDirectory() as temp_dir:
            path = Path(temp_dir) / "er.a5er"
            text = self.ER.read_text(encoding="utf-8")
            self.assertIn(old, text)
            path.write_text(text.replace(old, new, 1), encoding="utf-8")
            return render_ddl(path)[0]

    def test_same_as_a5sql_output(self) -> None:
        # A5:SQL Mk-2 2.20.2 が実際に出力した DDL と、そのときの ER
        expected = (self.FIXTURES / "a5sql-2.20.2.sql").read_text(encoding="utf-8")
        self.assertEqual(split_header(expected)[1], render_ddl(self.FIXTURES / "a5sql-2.20.2.a5er")[0])

    def test_er_changes_are_reflected(self) -> None:
        cases = (
            ('"reason","varchar(200)",,', '"reason","varchar(100)","NOT NULL",', "  , reason varchar(100) NOT NULL\n"),
            ("Index=work_schedule_uk1=1,", "Index=work_schedule_uk1=0,", "CREATE INDEX work_schedule_uk1\n"),
            ("Fields2=policy_name", "Fields2=role_name", "FOREIGN KEY (role_name) REFERENCES policies(policy_name);"),
            ("DefaultFkName=%0:s_FK%1:d", "DefaultFkName=FK_%0:s_%1:d", "ADD CONSTRAINT FK_work_actual_2 FOREIGN KEY (work_schedule_id)"),
        )
        for old, new, expected in cases:
            with self.subTest(new):
                self.assertNotIn(expected, self._render())
                self.assertIn(expected, self._render(old, new))

    def test_unsupported_settings_are_errors(self) -> None:
        cases = (
            ('"reason","varchar(200)",,,""', '"reason","varchar(200)",,,"\'\'"'),  # 既定値
            ('"reason","varchar(200)",,,"",""', '"reason","varchar(200)",,,"","補足"'),  # コメント
            ('"reason","varchar(200)"', '"reason","@REASON"'),  # ドメイン
            ("=1,employee_id,work_date", "=1,employee_id,work_date DESC"),
            ("Fields2=employee_id", "Fields2=employee_id,id"),  # 複数列の外部キー
            ("RelationType2=3", "RelationType2=4"),
            ("Dependence=0", "OnDelete=CASCADE"),
            ("TableOption=", "TableOption=TABLESPACE x"),
            ("CreateFk=1", "CreateFk=0"),
            ("[Relation]", "[View]"),
        )
        for old, new in cases:
            with self.subTest(new), self.assertRaises(ParseError):
                self._render(old, new)

    def test_command_checks_and_updates_files(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            path = Path(temp_dir) / "a.sql"
            content = render_ddl(self.ER)[0]
            command = ["ddl", "--er", str(self.ER), str(path)]
            header = "-- Date/Time    : 2026/01/01 00:00:00\n\n/*\n  説明\n*/\n\n"
            path.write_bytes((header + content).replace("\n", "\r\n").encode("utf-8-sig"))
            self.assertEqual(0, docsync_main([*command, "--check"]))  # 説明文・改行コード・BOM の違いは無視する
            for old, new in (("REFERENCES employee(id)", "REFERENCES employee(no)"), ("IS '理由';", "IS '備考';")):
                path.write_text(header + content.replace(old, new, 1), encoding="utf-8")
                self.assertEqual(1, docsync_main([*command, "--check"]))
                self.assertEqual(0, docsync_main(command))
                self.assertEqual(header + content, path.read_text(encoding="utf-8"))  # 説明文は残す
            path.unlink()
            self.assertEqual(1, docsync_main([*command, "--check"]))
            self.assertEqual(0, docsync_main(command))
            self.assertEqual(0, docsync_main([*command, "--check"]))


class ScreenImplTest(unittest.TestCase):
    """画面設計書と画面実装(Nuxt)の照合。"""

    SCREEN_ROOT = REPO_ROOT / "src" / "NuxtSample" / "app"

    def test_sample_screen_is_implemented(self) -> None:
        _, screens = load_docs(DOCS_ROOT)
        self.assertEqual([], [str(i) for i in check_screens_impl(screens, self.SCREEN_ROOT)])

    def test_missing_implementation_is_reported(self) -> None:
        _, screens = load_docs(DOCS_ROOT)
        with tempfile.TemporaryDirectory() as temp_dir:
            messages = [i.message for i in check_screens_impl(screens, Path(temp_dir))]
        self.assertEqual(len(screens), len(messages))
        for screen, message in zip(screens, messages):
            self.assertIn(f"画面の実装がありません: {screen.meta['id']}", message)

    def test_unknown_screen_id_in_code_is_reported(self) -> None:
        _, screens = load_docs(DOCS_ROOT)
        with tempfile.TemporaryDirectory() as temp_dir:
            root = Path(temp_dir)
            (root / "a.vue").write_text(" ".join(s.meta["id"] for s in screens), encoding="utf-8")
            (root / "b.ts").write_text("// SCR-WRK-999", encoding="utf-8")
            (root / "node_modules").mkdir()
            (root / "node_modules" / "c.ts").write_text("// SCR-WRK-888", encoding="utf-8")  # 除外される
            messages = [i.message for i in check_screens_impl(screens, root)]
        self.assertEqual(["設計書にない画面 ID を参照しています: SCR-WRK-999"], messages)

    def test_planned_screen_may_have_no_implementation(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            docs_root = Path(temp_dir) / "design"
            shutil.copytree(DOCS_ROOT, docs_root)
            screen = next((docs_root / "screens").glob("SCR-WRK-010_*.md"))
            screen.write_text(
                screen.read_text(encoding="utf-8").replace("id: SCR-WRK-010\n", "id: SCR-WRK-010\ncode-status: planned\n", 1),
                encoding="utf-8",
            )
            _, screens = load_docs(docs_root)
            screens = [s for s in screens if s.meta["id"] == "SCR-WRK-010"]
            empty = Path(temp_dir) / "empty"
            empty.mkdir()
            self.assertEqual([], check_screens_impl(screens, empty))


class ScreenItemTest(unittest.TestCase):
    """画面設計書の「画面固有」の振る舞いと E2E の照合。"""

    E2E = REPO_ROOT / "tests" / "AspNetCoreSample.Spa.Test"

    def _messages(self, old: str = "", new: str = "", doc_old: str = "", doc_new: str = "") -> list[str]:
        with tempfile.TemporaryDirectory() as temp_dir:
            docs_root = Path(temp_dir) / "design"
            shutil.copytree(DOCS_ROOT, docs_root)
            e2e = Path(temp_dir) / "e2e" / "SpaWorkScheduleTest.cs"
            e2e.parent.mkdir()
            for source in self.E2E.glob("*.cs"):
                shutil.copy(source, e2e.parent)
            for path, before, after in ((e2e, old, new), (next((docs_root / "screens").glob("SCR-WRK-010_*.md")), doc_old, doc_new)):
                text = path.read_text(encoding="utf-8")
                self.assertIn(before, text)
                path.write_text(text.replace(before, after, 1), encoding="utf-8")
            _, screens = load_docs(docs_root)
            return [issue.message for issue in check_e2e(screens, e2e.parent)]

    def test_committed_e2e_covers_all_items(self) -> None:
        _, screens = load_docs(DOCS_ROOT)
        self.assertEqual([], [str(i) for i in check_e2e(screens, self.E2E)])

    def test_changed_items_need_e2e(self) -> None:
        item = "- SCR-WRK-010-09: 未保存の変更がある間は非活性(保存を先に促す)"
        for new, expected in (
            (item + "\n- SCR-WRK-010-99: 新しい振る舞い", ["E2E がありません: // SCR-WRK-010-99: 新しい振る舞い"]),
            ("- SCR-WRK-010-09: いつでも活性", ["E2E がありません: // SCR-WRK-010-09: いつでも活性", "画面設計書にありません"]),
            (item + "\n- ID のない振る舞い", ["ID がありません"]),
            (item + "\n" + item, ["ID が重複しています: SCR-WRK-010-09"]),
        ):
            with self.subTest(new):
                messages = self._messages(doc_old=item, doc_new=new)
                self.assertEqual(len(expected), len(messages), messages)
                for text, message in zip(expected, messages):
                    self.assertIn(text, message)

    def test_common_items_need_e2e_on_each_screen(self) -> None:
        item = "- COM-SCR-003-05: 1ページに20件を表示し、総件数を表示する"
        with tempfile.TemporaryDirectory() as temp_dir:
            docs_root = Path(temp_dir) / "design"
            shutil.copytree(DOCS_ROOT, docs_root)
            common = docs_root / "ssot" / "screens-common.md"
            text = common.read_text(encoding="utf-8")
            self.assertIn(item, text)
            common.write_text(text.replace(item, item + "\n- COM-SCR-003-99: 新しい振る舞い"), encoding="utf-8")
            aggregates, screens = load_docs(docs_root)
            messages = [issue.message for issue in check_e2e(screens, self.E2E)]
            # 1 つの画面の E2E だけでは足りず、展開した 3 つの一覧画面のすべてに必要
            self.assertEqual(
                [f"画面固有の振る舞いを確かめる E2E がありません: // {screen}/COM-SCR-003-99: 新しい振る舞い" for screen in ("SCR-EMP-011", "SCR-WRK-011", "SCR-WRK-111")],
                messages,
            )
            # 画面設計書の展開が古いことも検出する
            stale = [issue.message for issue in check_docs(aggregates, screens)]
            self.assertEqual(3, len(stale), stale)
            self.assertTrue(all("展開が最新ではありません: COM-SCR-003#振る舞い" in message for message in stale), stale)

    def test_common_items_format(self) -> None:
        item = "- COM-SCR-004-01: 従業員は、登録画面と同じ方法で選ぶ。「すべて」は条件なし"
        for new, expected in (
            ("- 従業員は、登録画面と同じ方法で選ぶ", "の形で書いてください"),
            ("- COM-SCR-003-11: 組が違う", "の形で書いてください"),
            (item + "\n" + item, "ID が重複しています: COM-SCR-004-01"),
            (item + "\n\n### COM-SCR-005 使わない組\n#### 振る舞い\n- COM-SCR-005-01: 内容", "使う画面がありません: COM-SCR-005"),
            ("- COM-SCR-004-01: API で従業員を選ぶ", "方式に依存する用語"),
        ):
            with self.subTest(new), tempfile.TemporaryDirectory() as temp_dir:
                docs_root = Path(temp_dir) / "design"
                shutil.copytree(DOCS_ROOT, docs_root)
                common = docs_root / "ssot" / "screens-common.md"
                text = common.read_text(encoding="utf-8")
                self.assertIn(item, text)
                common.write_text(text.replace(item, new), encoding="utf-8")
                issues = [i.message for i in check_docs(*load_docs(docs_root)) if i.path == common]
                self.assertEqual(1, len(issues), issues)
                self.assertIn(expected, issues[0])

    def test_comment_must_be_verified_in_a_running_test(self) -> None:
        comment = "        // SCR-WRK-010/COM-SCR-001-01: 業務エラーは、エラーコードとメッセージをそのまま画面上部に表示する(画面側で文言を持たない)\n"
        check = "".join(
            f'        await Expect(page.GetByRole(AriaRole.Alert)).ToContainTextAsync("{text}");\n' for text in ("WRK-E002", "同一従業員・勤務日の予定が既に存在します")
        )
        fact = "    [Fact(Timeout = 240_000)]\n    [Trait(\"Category\", nameof(SpaWorkScheduleTest))]\n    public async ValueTask 同じ勤務日の登録"
        for old, new, expected in (
            (comment, "", "E2E がありません: // SCR-WRK-010/COM-SCR-001-01"),
            (comment + check, comment, "確認(Expect / Assert / WaitForURLAsync)がありません"),
            (fact, fact.replace("240_000", '240_000, Skip = "あとで"'), "スキップされています"),
        ):
            with self.subTest(expected):
                messages = self._messages(old, new)
                self.assertEqual(1, len(messages), messages)
                self.assertIn(expected, messages[0])



class ScreenFieldTest(unittest.TestCase):
    """画面設計書の「画面項目」の表と、画面の実装・OpenAPI 定義の照合。"""

    APP = REPO_ROOT / "src" / "NuxtSample" / "app"
    OPENAPI = REPO_ROOT / "src" / "AspNetCoreSample.WebApi" / "OpenAPI" / "swagger.json"
    LIST = "app/pages/work-schedules/index.vue"
    NEW = "app/pages/work-schedules/new.vue"
    DETAIL = "app/pages/work-schedules/[id].vue"
    LIST_DOC = "design/screens/SCR-WRK-011_勤務予定一覧.md"
    ENTRY_DOC = "design/screens/SCR-WRK-010_勤務予定登録.md"

    def _messages(self, *edits: tuple[str, str, str]) -> list[str]:
        with tempfile.TemporaryDirectory() as temp_dir:
            root = Path(temp_dir)
            shutil.copytree(DOCS_ROOT, root / "design")
            shutil.copytree(self.APP / "pages", root / "app" / "pages")
            shutil.copytree(self.APP / "components", root / "app" / "components")
            shutil.copy(self.OPENAPI, root / "swagger.json")
            for name, before, after in edits:
                text = (root / name).read_text(encoding="utf-8")
                self.assertIn(before, text)
                (root / name).write_text(text.replace(before, after), encoding="utf-8")
            _, screens = load_docs(root / "design")
            return [issue.message for issue in check_screen_fields(screens, root / "app", root / "swagger.json")]

    def test_committed_screens_match(self) -> None:
        self.assertEqual([], self._messages())

    def test_differences_are_reported(self) -> None:
        row = "| 明細件数 | 表示 | `detailCount` | |\n"
        cases = (
            ("列を画面から消す", (self.LIST, '<th class="p-2 font-medium">明細件数</th>', ""), "「明細件数」(表示)が画面の実装にありません: index.vue"),
            ("列をコメントにする", (self.LIST, '<th class="p-2 font-medium">明細件数</th>', "<!-- <th>明細件数</th> -->"), "「明細件数」(表示)が画面の実装にありません"),
            ("値だけを消す", (self.LIST, "{{ item.detailCount }}", ""), "API の項目を使っていません: detailCount"),
            ("設計書から消す", (self.LIST_DOC, row, ""), "「明細件数」(表示か入力)が、画面設計書 SCR-WRK-011 の画面項目にありません"),
            ("設計書に足す", (self.LIST_DOC, row, row + "| 確定者 | 表示 | - | |\n"), "「確定者」(表示)が画面の実装にありません"),
            ("別のファイルにはある項目を消す", (self.NEW, 'label="勤務日"', ""), "「勤務日」(入力)が画面の実装にありません: new.vue"),
            ("ボタンを足す", (self.DETAIL, "    <template v-if=\"view\">", "    <button>複写</button>\n    <template v-if=\"view\">"), "「複写」(ボタン)が、画面設計書 SCR-WRK-010 の画面項目にありません"),
            ("文言を式にする", (self.LIST, "明細件数</th>", "明細件数</th><th>{{ title }}</th>"), "文言が式のため"),
            ("応答の項目名を変える", ("swagger.json", '"detailCount"', '"lineCount"'), "API の応答に項目がありません: detailCount"),
            ("検索条件の名前を変える", ("swagger.json", '"name": "From"', '"name": "Since"'), "API の入力に項目がありません: from"),
            ("画面にない操作", (self.LIST_DOC, "| 検索 | ボタン | OP-WRK-011 |", "| 検索 | ボタン | OP-WRK-010 |"), "画面の operations にある操作 ID"),
            ("遷移先がない", (self.LIST_DOC, "| 新規登録 | リンク | SCR-WRK-010 |", "| 新規登録 | リンク | SCR-WRK-999 |"), "遷移先の画面設計書がありません: SCR-WRK-999"),
            ("種類の誤り", (self.LIST_DOC, "| 明細件数 | 表示 |", "| 明細件数 | 列 |"), "画面項目を読み取れません"),
            ("重複", (self.LIST_DOC, row, row + row), "画面項目が重複しています: 明細件数(表示)"),
            ("ファイル名の誤り", (self.LIST_DOC, "### 一覧(`pages/work-schedules/index.vue`)", "### 一覧(`pages/work-schedules/list.vue`)"), "実装のファイルがありません: pages/work-schedules/list.vue"),
            ("節がない", (self.LIST_DOC, "## 画面項目\n", "## 項目\n"), "画面の実装のファイルがありません: pages/work-schedules/index.vue"),
        )
        for name, edit, expected in cases:
            with self.subTest(name):
                messages = self._messages(edit)
                self.assertTrue(any(expected in message for message in messages), messages)

    def test_child_component_cannot_be_omitted(self) -> None:
        messages = self._messages(
            (self.ENTRY_DOC, "### 明細の行(`components/WorkScheduleDetailsEditor.vue`)", "## 明細の行"),
            ("app/components/WorkScheduleDetailsEditor.vue", "SCR-WRK-010", ""),
        )
        # 部品を使う画面(SCR-WRK-010 と SCR-WRK-110)のそれぞれで報告する
        self.assertEqual(["画面項目の節に、画面の実装のファイルがありません: components/WorkScheduleDetailsEditor.vue"] * 2, messages)

    def test_shared_component_is_written_once(self) -> None:
        actual_doc = "design/screens/SCR-WRK-110_勤務実績登録.md"
        heading = "### 明細の行(`components/WorkScheduleDetailsEditor.vue`)\n"
        table = "| 画面項目 | 種類 | 対応 | 備考 |\n|---|---|---|---|\n| 開始 | 入力 | `startTime` | |\n\n"
        cases = (
            ("重複", (actual_doc, "## 操作:登録ボタン", heading + table + "## 操作:登録ボタン"), "1 か所にだけ書いてください(SCR-WRK-010 にあります)"),
            ("参照がない", (actual_doc, "行は SCR-WRK-010 の「明細の行」", ""), "画面項目の節に SCR-WRK-010 の「明細の行」 と書いてください"),
            ("別の部品への参照だけがない", (actual_doc, "SCR-WRK-010 の「従業員の選択」", "SCR-WRK-010"), "画面項目の節に SCR-WRK-010 の「従業員の選択」 と書いてください"),
            ("この画面の API にない項目", (actual_doc, "operations: [OP-WRK-101, OP-WRK-102, ", "operations: ["), "「開始」(入力)を、この画面で使えません"),
        )
        for name, edit, expected in cases:
            with self.subTest(name):
                messages = self._messages(edit)
                self.assertTrue(any(expected in message for message in messages), messages)

    def test_vue_template_is_parsed(self) -> None:
        template = parse_vue(
            '<script setup>const th = "<th>x</th>"</script>\n<template>\n  <th v-if="a > b" />\n'
            '  <p>{{ a < b ? "<dt>" : c }}</p>\n  <dt\n    :title="view.name"\n  >\n    氏名\n  </dt>\n'
            '  <NuxtLink to="/x"><button>追加</button></NuxtLink>\n  <!-- <dt>旧</dt> -->\n</template>\n'
        )
        self.assertEqual([(5, "氏名"), (10, "追加"), (10, "追加")], [(e.line, e.text) for e in template.elements])
        self.assertLessEqual({"a", "b", "c", "view", "name"}, template.bound_words)

    def test_nuxt_ui_components_are_parsed(self) -> None:
        template = parse_vue(
            '<template>\n  <UFormField label="氏名"><UInput /></UFormField>\n  <UButton to="/x">戻る</UButton>\n'
            '  <UButton @click="save">保存</UButton>\n  <UButton label="削除" />\n  <UFormField :label="title" />\n</template>\n'
        )
        self.assertEqual(
            [("氏名", ("入力",)), ("戻る", ("リンク",)), ("保存", ("ボタン",)), ("削除", ("ボタン",)), ("{{}}", ("入力",))],
            [(e.text, e.kinds) for e in template.elements],
        )


if __name__ == "__main__":
    unittest.main()
