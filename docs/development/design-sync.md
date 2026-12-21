---
related:
  - path: ../design/index.md
    note: "設計書の規約（ID・マーカー・未確定事項）"
  - path: ../architecture/webapi.md
    note: "Minimal API の実装規則"
  - path: testing.md
    note: "テストの種類と実行方法"
  - path: ci-cd.md
    note: "GitHub Actions のワークフロー"
---
# 設計書と実装の整合性チェック

設計書（`docs/design/`）と、実装・テスト・ER 図がずれないように、機械で検査する仕組みです。
設計書を「業務ルールとデータ更新仕様の唯一の正」とし、コードやテストが設計書と食い違うと、コミット時と CI で失敗します。

## 仕組みの全体

| 層 | 場所 | 役割 |
| -- | ---- | ---- |
| DocSync | `tools/docsync/`（Python 標準ライブラリのみ） | 設計書の展開と、設計書とコード・ER・テストの照合 |
| doclinks | `tools/doclinks/` | 関連文書の一致検査（`related.py`）と、リンク切れ検査（`check_links.py`） |
| lefthook | `lefthook.yml` | コミット時に、上記の軽い検査を並列で実行する |
| CI | `.github/workflows/main.yml` の `lint` ジョブ | 同じ検査に加えて、DocSync の単体テストを実行する |

設計書の書き方（ID の規約、マーカー、未確定事項の表）は [設計書の規約](../design/index.md) を参照してください。

## 実行方法

リポジトリのルートで実行します。

```bash
# 画面設計書の ssot マーカーと、未確定事項の一覧を展開する（書き換える）
bash tools/docsync/run.sh expand

# 展開結果が最新かだけを確認する（書き換えない）
bash tools/docsync/run.sh expand --check

# 設計書の整合性を検査する（設計書だけ）
bash tools/docsync/run.sh check

# CI と同じ検査（設計書・コード・ER・テストを照合する）
bash tools/docsync/run.sh check \
  --code-root src/AspNetCoreSample.WebApi \
  --er er.a5er \
  --test-root tests/AspNetCoreSample.WebApi.Test --screen-root src/NuxtSample/app

# DocSync 自身の単体テスト
python3 -m unittest discover -s tools/docsync/tests

# 関連文書とリンク切れ
python3 -I tools/doclinks/related.py docs            # 検査（直すときは --write）
python3 -I tools/doclinks/check_links.py docs
```

| オプション | 対象 | 照合する内容 |
| ---------- | ---- | ------------ |
| なし | 設計書 | ID の重複、節の有無、DT の定義と参照、更新するテーブルの記載、画面のマーカー、未確定事項 |
| `--code-root` | `Features/` 配下のコード | 次の「コードとの照合」を参照 |
| `--er` | A5M2 の ER ファイル | 設計書のテーブルが ER に存在すること |
| `--test-root` | テストコード | 設計書の DT（ディシジョンテーブル）がテストから参照されていること |
| `--screen-root` | 画面の実装（Nuxt の `app/`） | 画面設計書の画面 ID が実装のソースに書かれていること |

## 検査の内容

### 設計書だけの検査

- 塊の設計書（`ssot/aggregates/AGG-*.md`）の front matter に `id` / `name` / `root` / `code` がある
- ファイル名が塊の ID で始まる
- 操作 ID（`OP-xxx-nnn`）と DT の ID が重複していない。参照している DT が定義されている
- 画面設計書（`screens/SCR-*.md`）のマーカーが、存在する操作と節を指している
- 更新するテーブルが、構成一覧に載っている
- 未確定事項（`OPEN-xxx-nnn`）の書式・状態・参照・影響する操作が正しい

### コードとの照合（`--code-root`）

`code:` に書いたフォルダ（例: `Features/WorkSchedules`）に対して、次を検査します。

| 項目 | 内容 |
| ---- | ---- |
| 操作フォルダ | 設計書の操作 ID ごとに `OP-xxx-nnn/` フォルダがある |
| エンドポイント | 設計書の操作 ID が `*Endpoints.cs` の XML コメントに書かれている。逆に、設計書にない操作 ID は書けない |
| エラーコード | 設計書とコードの `WRK-Exxx` が互いに存在する |
| エラーメッセージ | 設計書とコードで同じエラーコードのメッセージが一致する（DT のセル内の `WRK-E012(メッセージ)` も対象） |
| 状態 | 設計書の状態遷移図の状態名と、`*Status.cs` の定数の `<summary>` が一致する |
| 未確定事項 | コードが参照する `OPEN-xxx-nnn` が表にある |

未実装の塊は、設計書の front matter に `code-status: planned` を書くと、上記のコードとの照合を省けます。実装したら削除してください。

### テストとの照合

DocSync の `--test-root` は、DT の ID がテストコードに書かれていることを確認します。DT の各行をテストケースにし、コメントやテスト名に DT の ID を書いてください（例: `// DT-WRK-001 登録可否`）。

### 画面との照合

`--screen-root` は、画面設計書（`SCR-xxx-nnn`）の画面 ID が、指定フォルダ配下の `.vue` / `.ts` / `.cs` / `.cshtml` / `.razor` にコメントなどで書かれていることを確認します。逆に、設計書にない画面 ID を実装が参照していてもエラーです。実装前の画面は、画面設計書の front matter に `code-status: planned` を書くと省けます。

## テストの検査

DocSync 以外のテストは xunit で、設計書を実際に読み取って検査します。

| テスト | 内容 |
| ------ | ---- |
| `WorkScheduleTableAccessTest` / `WorkActualTableAccessTest` | 設計書の「データ更新仕様」「取得内容」の表と、操作が実際に触るテーブルと更新操作の一致 |
| `FeatureArchitectureTest` | 縦割りの機能単位の規約（依存方向、Saver だけが更新する、生 SQL を書かない など） |

## よくあるエラーと直し方

| メッセージ | 原因と対処 |
| ---------- | ---------- |
| `ssot マーカー展開が最新ではありません` | 設計書を直したが、画面設計書へ展開していない。`docsync expand` を実行する |
| `未確定事項の一覧が最新ではありません` | 同上。`docs/design/index.md` の一覧を `docsync expand` で再生成する |
| `設計書のエラーコードがコードにありません` / `コードのエラーコードが設計書にありません` | エラーコードの追加・削除が片方だけになっている。設計書の表とコードの `*Errors.cs` をそろえる |
| `エラーメッセージが設計書とコードで異なります` | 文言が食い違っている。コードの文言は API の応答に出るため、通常は設計書をコードに合わせる |
| `設計書の状態がコードにありません` | 状態遷移図の状態名と、`*Status.cs` の `<summary>` が一致していない |
| `操作 OP-xxx のエンドポイントがコードにありません` | `*Endpoints.cs` のハンドラーに `/// <summary>OP-xxx 操作名</summary>` を書く |
| `画面の実装がありません` | 画面を実装したソースに、`<!-- SCR-xxx-nnn -->` や `// SCR-xxx-nnn` のようにコメントで画面 ID を書く |
| `ディシジョンテーブルがテストから参照されていません` | その DT のテストを追加し、DT の ID をコメントに書く |
| `ER に存在しないテーブルです` | 設計書のテーブル名が `er.a5er` にない。ER を更新する（`sqldef.sh` の運用に従う） |
| `解決済みの未確定事項は表から削除してください` | 未確定事項を確定したら、状態を変えず、表の行ごと削除して、本文とコードの参照も外す |
| `関連文書` の不一致 | front matter の `related:` を直し、`related.py --write` で本文を再生成する |

## 新しい設計書・機能を追加する手順

1. 設計書を書く。塊は `docs/design/ssot/aggregates/AGG-xxx-nnn_名前.md`、画面は `docs/design/screens/SCR-xxx-nnn_名前.md` に置き、規約は [設計書の規約](../design/index.md) に従う
2. 実装前の塊は、front matter に `code-status: planned` を書く
3. `docsync expand` を実行して、画面設計書と未確定事項の一覧を展開する
4. 実装する。`Features/<code>/OP-xxx-nnn/` に、更新系は Command / Validator / Handler、参照系は Query を置く。エンドポイントは [Minimal API の実装規則](../architecture/webapi.md) に従い、XML コメントの `summary` に操作 ID を書く
5. エラーコードと状態を `*Errors.cs` / `*Status.cs` に書く。設計書と同じコード・文言・状態名にする
6. テストを書く。DT の各行をケースにして DT の ID を書き、テーブルアクセステストの対象操作に加える。`FeatureArchitectureTest` の `Features` にも機能を追加する
7. 画面を実装したら、画面のソースにコメントで画面 ID（`SCR-xxx-nnn`）を書く
8. `code-status: planned` を外し、`docsync check` を CI と同じ引数で実行して通ることを確認する

## 関連する仕組み

- コミット時の検査の一覧は、`AGENTS.md` の「Lint」を参照
- `docs/` 全体のリンク切れ・関連文書の検査は、`tools/doclinks/` の 2 つのスクリプトが担当する

<!-- related:begin auto-generated by tools/doclinks/related.py -->
## 関連文書

- [設計書サンプル(塊→操作→画面)](../design/index.md) — 設計書の規約（ID・マーカー・未確定事項）
- [Web API 処理方式](../architecture/webapi.md) — Minimal API の実装規則
- [テスト](testing.md) — テストの種類と実行方法
- [CI/CD パイプライン](ci-cd.md) — GitHub Actions のワークフロー
<!-- related:end -->
