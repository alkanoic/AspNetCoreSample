# DocSync

設計書（`docs/design/`）と、実装・ER・テストの整合性を検査する CLI です。Python 標準ライブラリだけで動きます。

利用手順・検査の内容・エラーの直し方は [docs/development/design-sync.md](../../docs/development/design-sync.md) を参照してください。

```bash
bash tools/docsync/run.sh expand --check
bash tools/docsync/run.sh check --code-root src/AspNetCoreSample.WebApi --er er.a5er --test-root tests/AspNetCoreSample.WebApi.Test --screen-root src/NuxtSample/app --openapi src/AspNetCoreSample.WebApi/OpenAPI/swagger.json --e2e-root tests/AspNetCoreSample.Spa.Test
python3 -m unittest discover -s tools/docsync/tests
```

## モジュール構成

| ファイル | 役割 |
| -------- | ---- |
| `docsync/cli.py` | サブコマンド（`expand` / `agree` / `generate` / `api-list` / `identifiers` / `ddl` / `schema` / `check`）とオプション |
| `docsync/parser.py` | 設計書（塊・画面）の読み取り。ID の正規表現、Markdown 表、front matter |
| `docsync/definitions.py` | 設計書の表（エラーコード・状態）の読み取り |
| `docsync/abbreviations.py` | エラーコードの一覧から、文書サイトでメッセージを出すための定義を生成 |
| `docsync/agreement.py` | 塊の設計書の業務の節から、顧客との合意用の文書（`docs/design/agreements/`）を生成し、合意した内容の版と比べて状態を決める |
| `docsync/independence.py` | 設計書に、画面や API の方式に依存する用語（HTTP、Nuxt など）がないことの検査 |
| `docsync/apilist.py` | `swagger.json` から文書の API 一覧を生成し、文書の API のパスを照合 |
| `docsync/identifiers.py` | 文書に書かれたコードの識別子とパスが、リポジトリに実在することを検査 |
| `docsync/screenfields.py` | 画面設計書の「画面項目」の表と、画面の文言・`swagger.json` の項目の照合 |
| `docsync/screenitems.py` | 画面設計書の「画面固有」と共通の振る舞い（COM）と、E2E のコメントの照合 |
| `docsync/ddl.py` | ER（`er.a5er`）から、A5:SQL Mk-2 と同じ書式の DDL を生成 |
| `docsync/schema.py` | DDL・EF モデル・文書の列の表を照合 |
| `docsync/decisions.py` | 判定表（DT）の行・不変条件（INV）と、テストのコメントの読み取り |
| `docsync/coverage.py` | 判定表（DT）の条件の組の漏れと重複の検査 |
| `docsync/generate.py` | 設計書の表から `*Errors.cs` / `*Status.cs` / `*Policies.cs`、画面用の TypeScript の定数、権限の初期データの SQL を生成 |
| `docsync/checks.py` | 展開と各検査（ID・テーブル・画面・状態・エラーコード・メッセージ・エンドポイント・DT のテスト参照・画面の実装・ER） |
| `docsync/openitems.py` | 未確定事項（`OPEN-xxx-nnn`）の検査と、`docs/design/index.md` の一覧の展開 |
| `tests/test_docsync.py` | 単体テスト。実際の設計書とコードを使い、壊した一時コピーで検査が検出することを確かめる |

## 検査を追加するとき

1. `docsync/checks.py` に検査の関数を足し、`check_docs`（設計書だけ）か `_check_code_root`（コードとの照合）から呼ぶ
2. `tests/test_docsync.py` に、「実データは通る」と「壊すと検出する」の両方のテストを足す
3. CI（`.github/workflows/main.yml`）と `lefthook.yml` の呼び出しに、新しいオプションが必要なら足す
4. [利用手順](../../docs/development/design-sync.md) の「検査の内容」と「よくあるエラー」に書く
