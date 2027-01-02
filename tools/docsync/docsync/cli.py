"""DocSync CLI。"""

from __future__ import annotations

import argparse
from itertools import zip_longest
from pathlib import Path
import sys

from .agreement import agreement_files, count_states, record_agreement
from .apilist import check_api_paths, expand_api_lists, load_operations
from .ddl import DEFAULT_HEADER, render_ddl, split_header
from .generate import generated_files
from .identifiers import check_identifiers, load_index
from .abbreviations import abbreviations_path, render_abbreviations
from .checks import Issue, check_code_root, check_docs, check_er, check_screens_impl, check_tests, expand_aggregate, expand_screen
from .openitems import count_open, expand_index
from .parser import ParseError, load_docs, parse_aggregate
from .schema import check_schema
from .screenfields import check_screen_fields
from .screenitems import check_e2e

REPO_ROOT = Path(__file__).resolve().parents[3]
DEFAULT_DOCS = REPO_ROOT / "docs" / "design"


def _build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        prog="docsync",
        description="SSOT 設計書の ssot マーカー展開と整合性検査を行います。",
    )
    subparsers = parser.add_subparsers(dest="command", required=True)

    expand = subparsers.add_parser("expand", help="画面設計書の ssot マーカーを展開し、合意用の文書を生成します")
    expand.add_argument("--docs", type=Path, default=DEFAULT_DOCS, help="設計書ルート")
    expand.add_argument(
        "--check",
        action="store_true",
        help="書き換えずに展開結果の差分だけを確認します",
    )

    agree = subparsers.add_parser("agree", help="顧客と合意した内容の版を、設計書に記録します")
    agree.add_argument("aggregate", help="塊の ID (例: AGG-WRK-001)")
    agree.add_argument("--version", required=True, help="合意した文書に書かれている「内容の版」 (例: v0123abcd)")
    agree.add_argument("--docs", type=Path, default=DEFAULT_DOCS, help="設計書ルート")

    generate = subparsers.add_parser("generate", help="設計書の表から C# と TypeScript の定数(エラーコード・状態・権限ポリシー)と初期データの SQL を生成します")
    generate.add_argument("--docs", type=Path, default=DEFAULT_DOCS, help="設計書ルート")
    generate.add_argument("--code-root", type=Path, required=True, help="コードルート (例: src/AspNetCoreSample.WebApi)")
    generate.add_argument("--root-namespace", required=True, help="コードルートの名前空間 (例: AspNetCoreSample.WebApi)")
    generate.add_argument(
        "--seed-dir",
        type=Path,
        action="append",
        default=[],
        help="権限ポリシーの初期データの SQL を出力するフォルダ (複数指定できる)",
    )
    generate.add_argument("--ts-dir", type=Path, help="画面で使う TypeScript の定数を出力するフォルダ (例: src/NuxtSample/app/constants/generated)")
    generate.add_argument("--check", action="store_true", help="書き換えずに生成結果が最新かだけを確認します")

    api_list = subparsers.add_parser("api-list", help="OpenAPI 定義から文書の API 一覧を生成し、文書の API のパスを照合します")
    api_list.add_argument("--openapi", type=Path, required=True, help="OpenAPI 定義 (例: src/AspNetCoreSample.WebApi/OpenAPI/swagger.json)")
    api_list.add_argument("--docs-root", type=Path, default=REPO_ROOT / "docs", help="文書のルート")
    api_list.add_argument("--check", action="store_true", help="書き換えずに一覧が最新かだけを確認します")

    identifiers = subparsers.add_parser("identifiers", help="文書に書かれたコードの識別子とパスが、リポジトリに実在することを検査します")
    identifiers.add_argument("--root", type=Path, default=REPO_ROOT, help="リポジトリのルート")
    identifiers.add_argument("targets", type=Path, nargs="+", help="検査する文書かフォルダ (例: docs AGENTS.md)")

    ddl = subparsers.add_parser("ddl", help="ER から PostgreSQL の DDL を生成します(A5:SQL Mk-2 の出力と同じ書式)")
    ddl.add_argument("--er", type=Path, required=True, help="A5M2 ER ファイル (例: er.a5er)")
    ddl.add_argument("--check", action="store_true", help="書き換えずに DDL が最新かだけを確認します")
    ddl.add_argument("targets", type=Path, nargs="+", help="生成する DDL のファイル (複数指定できる)")

    schema = subparsers.add_parser("schema", help="DDL・EF モデル・文書の列の表を照合します")
    schema.add_argument("--ddl", type=Path, required=True, help="PostgreSQL の DDL")
    schema.add_argument("--ef-models", type=Path, required=True, help="EF モデルのフォルダ (例: src/AspNetCoreSample.DataModel/Models)")
    schema.add_argument("--doc", type=Path, required=True, help="エンティティの列の表がある文書 (例: docs/projects/datamodel.md)")

    check = subparsers.add_parser("check", help="設計書の整合性を検査します")
    check.add_argument("--docs", type=Path, default=DEFAULT_DOCS, help="設計書ルート")
    check.add_argument("--code-root", type=Path, help="コードルート (例: src/AspNetCoreSample.WebApi)")
    check.add_argument("--er", type=Path, help="A5M2 ER ファイル (例: er.a5er)")
    check.add_argument("--screen-root", type=Path, help="画面の実装ルート (例: src/NuxtSample/app)")
    check.add_argument("--openapi", type=Path, help="OpenAPI 定義。--screen-root と合わせて指定し、画面項目に対応する API の項目を照合する (例: src/AspNetCoreSample.WebApi/OpenAPI/swagger.json)")
    check.add_argument("--e2e-root", type=Path, help="画面の E2E テストのルート (例: tests/AspNetCoreSample.Spa.Test)")
    check.add_argument("--test-root", type=Path, help="テストコードルート (例: tests/AspNetCoreSample.WebApi.Test)")
    return parser


def _run_expand(args: argparse.Namespace) -> int:
    aggregates, screens = load_docs(args.docs)
    issues = []
    changed = 0
    # 画面設計書と合意用の文書は塊の設計書から作るため、先に展開する
    for aggregate in aggregates:
        expanded, expand_issues = expand_aggregate(aggregate)
        issues.extend(expand_issues)
        if expanded != aggregate.text:
            changed += 1
            if args.check:
                issues.append(Issue(aggregate.path, "ssot マーカー展開が最新ではありません"))
            else:
                aggregate.path.write_text(expanded, encoding="utf-8")
                aggregate.text = expanded
                # 展開した節を、画面設計書にも展開するため
                aggregate.operations = parse_aggregate(aggregate.path).operations
    for screen in screens:
        expanded, expand_issues = expand_screen(screen, aggregates)
        issues.extend(expand_issues)
        if expanded != screen.text:
            changed += 1
            if args.check:
                issues.append(Issue(screen.path, "ssot マーカー展開が最新ではありません"))
            else:
                screen.path.write_text(expanded, encoding="utf-8")
    index_path = args.docs / "index.md"
    if index_path.is_file():
        index_text = index_path.read_text(encoding="utf-8")
        expanded_index = expand_index(index_text, aggregates, args.docs)
        if expanded_index is not None and expanded_index != index_text:
            changed += 1
            if args.check:
                issues.append(Issue(index_path, "未確定事項の一覧が最新ではありません"))
            else:
                index_path.write_text(expanded_index, encoding="utf-8")
    agreements, agreement_issues = agreement_files(aggregates, args.docs)
    issues.extend(Issue(path, message) for path, message in agreement_issues)
    generated = {**agreements, abbreviations_path(args.docs): render_abbreviations(aggregates)}
    for path, content in generated.items():
        if not path.is_file() or path.read_text(encoding="utf-8") != content:
            changed += 1
            if args.check:
                issues.append(Issue(path, "設計書から生成した文書が最新ではありません (docsync expand を実行してください)"))
            else:
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_text(content, encoding="utf-8")
    for issue in issues:
        print(issue, file=sys.stderr)
    if issues:
        return 1
    if args.check:
        print("ssot markers are up to date")
    else:
        print(f"expanded {changed} file(s)")
    return 0


def _run_agree(args: argparse.Namespace) -> int:
    try:
        path, text = record_agreement(load_docs(args.docs)[0], args.aggregate, args.version)
    except ValueError as error:
        print(error, file=sys.stderr)
        return 1
    path.write_text(text, encoding="utf-8")
    print(f"recorded {args.version} in {path.name}")
    return _run_expand(argparse.Namespace(docs=args.docs, check=False))


def _run_generate(args: argparse.Namespace) -> int:
    aggregates, screens = load_docs(args.docs)
    files, issues = generated_files(aggregates, args.code_root, args.root_namespace, args.seed_dir, args.ts_dir, screens)
    changed = 0
    for path, content in sorted(files.items()):
        current = path.read_text(encoding="utf-8") if path.is_file() else None
        if current == content:
            continue
        changed += 1
        if args.check:
            issues.append(Issue(path, "設計書から生成した内容と異なります (docsync generate を実行してください)"))
        else:
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(content, encoding="utf-8")
    for issue in issues:
        print(issue, file=sys.stderr)
    if issues:
        return 1
    print(f"generated files are up to date ({len(files)} file(s))" if args.check else f"generated {changed} file(s) of {len(files)}")
    return 0


def _run_api_list(args: argparse.Namespace) -> int:
    operations = load_operations(args.openapi)
    issues: list[Issue] = []
    changed = 0
    expanded: list[str | None] = []
    for path in sorted(args.docs_root.rglob("*.md")):
        text = path.read_text(encoding="utf-8")
        content, expand_issues, tags = expand_api_lists(path, text, operations)
        issues.extend(expand_issues)
        expanded.extend(tags)
        if content != text:
            changed += 1
            if args.check:
                issues.append(Issue(path, "API 一覧が最新ではありません (docsync api-list を実行してください)"))
            else:
                path.write_text(content, encoding="utf-8")
        issues.extend(check_api_paths(path, content, operations))
    if None not in expanded:
        issues.append(Issue(args.docs_root, "全 API の一覧(<!-- api-list:begin -->)がどの文書にもありません"))
    for issue in issues:
        print(issue, file=sys.stderr)
    if issues:
        return 1
    print(f"api lists are up to date ({len(operations)} operation(s))" if args.check else f"updated {changed} file(s)")
    return 0


def _run_identifiers(args: argparse.Namespace) -> int:
    missing = [target for target in args.targets if not target.exists()]
    if missing:
        print(f"検査する文書がありません: {', '.join(map(str, missing))}", file=sys.stderr)
        return 2
    index = load_index(args.root)
    documents = [path for target in args.targets for path in (sorted(target.rglob("*.md")) if target.is_dir() else [target])]
    issues = [issue for path in documents for issue in check_identifiers(path, path.read_text(encoding="utf-8"), index)]
    for issue in issues:
        print(issue, file=sys.stderr)
    if issues:
        return 1
    print(f"identifiers and paths in {len(documents)} document(s) exist in the source")
    return 0


def _run_ddl(args: argparse.Namespace) -> int:
    content, tables = render_ddl(args.er)
    issues: list[Issue] = []
    changed = 0
    for path in args.targets:
        header, body = split_header(path.read_text(encoding="utf-8")) if path.is_file() else ("", "")
        if body == content:
            continue
        changed += 1
        if args.check:
            issues.append(Issue(path, f"ER から生成した DDL と異なります (docsync ddl を実行してください): {_first_difference(body, content)}"))
        else:
            path.write_text((header or DEFAULT_HEADER) + content, encoding="utf-8")
    for issue in issues:
        print(issue, file=sys.stderr)
    if issues:
        return 1
    print(f"DDL is up to date with ER ({tables} table(s))" if args.check else f"generated {changed} file(s) of {len(args.targets)}")
    return 0


def _first_difference(current: str, expected: str) -> str:
    lines = zip_longest(current.splitlines(), expected.splitlines(), fillvalue="(行なし)")
    return next((f"{actual.strip()} → {generated.strip()}" for actual, generated in lines if actual != generated), "末尾の改行")


def _run_schema(args: argparse.Namespace) -> int:
    issues, tables = check_schema(args.ddl, args.ef_models, args.doc)
    for issue in issues:
        print(issue, file=sys.stderr)
    if issues:
        return 1
    print(f"DDL, EF models and docs have the same columns ({tables} table(s))")
    return 0


def _run_check(args: argparse.Namespace) -> int:
    aggregates, screens = load_docs(args.docs)
    issues = check_docs(aggregates, screens)
    if args.code_root:
        issues.extend(check_code_root(aggregates, args.code_root))
    if args.er:
        issues.extend(check_er(aggregates, args.er))
    if args.test_root:
        issues.extend(check_tests(aggregates, args.test_root))
    if args.screen_root:
        issues.extend(check_screens_impl(screens, args.screen_root))
        issues.extend(check_screen_fields(screens, args.screen_root, args.openapi))
    if args.e2e_root:
        issues.extend(check_e2e(screens, args.e2e_root))
    index_path = args.docs / "index.md"
    if index_path.is_file():
        index_text = index_path.read_text(encoding="utf-8")
        expanded_index = expand_index(index_text, aggregates, args.docs)
        if expanded_index is not None and expanded_index != index_text:
            issues.append(Issue(index_path, "未確定事項の一覧が最新ではありません (docsync expand を実行してください)"))
    for issue in issues:
        print(issue, file=sys.stderr)
    if issues:
        return 1
    print(
        f"ok: {len(aggregates)} aggregate(s), {len(screens)} screen(s), 0 issue(s), "
        f"open items: {count_open(aggregates)}, "
        f"agreements: {', '.join(f'{state} {count}' for state, count in count_states(aggregates).items())}"
    )
    return 0


def main(argv: list[str] | None = None) -> int:
    args = _build_parser().parse_args(argv)
    try:
        if args.command == "expand":
            return _run_expand(args)
        if args.command == "agree":
            return _run_agree(args)
        if args.command == "generate":
            return _run_generate(args)
        if args.command == "api-list":
            return _run_api_list(args)
        if args.command == "identifiers":
            return _run_identifiers(args)
        if args.command == "ddl":
            return _run_ddl(args)
        if args.command == "schema":
            return _run_schema(args)
        return _run_check(args)
    except ParseError as error:
        print(f"parse error: {error}", file=sys.stderr)
        return 2
