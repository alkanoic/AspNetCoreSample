# AGENTS.md - AspNetCoreSample

.NET / TypeScript / Java を混載した ASP.NET Core のサンドボックス・サンプルリポジトリ。
技術検証のために多数の機能が「デモ的に」同居している。**既存パターンに合わせて追加・修正するのを基本**とし、既存のデモを壊さないこと。

## 概要

- .NET 10（net10.0）ベース。`Directory.Build.props` で Roslynator + latest-Recommended アナライザー有効。
- 本番アプリは **Mvc**（画面）と **WebApi**（REST）の 2 本立て。Azure Web Apps にデプロイ。
- Aspire（AppHost / ServiceDefaults）でローカルオーケストレーション可。
- devcontainer 内で MySQL / PostgreSQL / MSSQL / Redis / Keycloak / nginx / pgadmin4 を docker compose 起動して開発する。

## ディレクトリ構成

| パス | 内容 |
| ---- | ---- |
| `src/AspNetCoreSample.Mvc/` | MVC+Razor、Vue/Lit/Htmx/SignalR/QrCode/Vite/Bootstrap/Blazor コンポーネント等のデモ実装 |
| `src/AspNetCoreSample.WebApi/` | REST API（標準 OpenAPI / Keycloak 認証・管理 API・CORS / gRPC は別） |
| `src/AspNetCoreSample.Grpc/` | gRPC サービス（Reflection 有効、`Protos/greet.proto`） |
| `src/AspNetCoreSample.ServiceDefaults/` | Aspire 共有設定（OpenTelemetry / リカバリ / Service Discovery） |
| `src/AspNetCoreSample.AppHost/` | Aspire オーケストレータ |
| `src/AspNetCoreSample.DataModel/` | EF Core モデル（PostgreSQL 向け `SampleContext`） |
| `src/AspNetCoreSample.Templates/` | ライブラリ保持（scaffold 用参照先） |
| `src/CodeGen/`, `CodeGen.Result/`, `CodeGen.Result.Kiota/`, `T4Execute/`, `T4Design/` | コード生成（CLI / 生成物の配置検証 / T4） |
| `src/NuxtSample/`, `src/typescript/` | Nuxt 4（pnpm 使用）、lit/vue-webcomponent/openapi-typescript/quicktype |
| `src/SpringBoot.Reports/` | Java（JasperReports） |
| `tests/` | xunit、Testcontainers、Playwright（C#） |
| `e2e/` | Node 版 Playwright E2E（develop/production）、Prisma、Allure |
| `.github/workflows/` | Azure デプロイ（main.yml でテスト成功時のみデプロイ） |
| `.devcontainer/`, `keycloak/`, `localstack/`, `sbom/` | 開発環境・Keycloak 設定・Lambda 局所テスト・CycloneDX SBOM |
| `.agents/skills/`, `skills-lock.json` | Agent Skills（自製 + 公式を混在）。`.agents/skills/` は Claude/Cursor/Codex/opencode 共通の汎用フォルダ、`skills-lock.json` で公式スキルのバージョン管理 |

## 処理方式（実装規則）

- エラーコード・メッセージ・状態・権限ポリシーの定数（`*Errors.cs` / `*Status.cs` / `*Policies.cs`）、区分値の定数（`WorkActualDifferenceType.cs` など）と、権限の初期データ（`102_policies.generated.sql`）は設計書の表から生成する。手で編集しないこと。設計書を直したら `docsync generate` を実行する（引数は `docs/development/design-sync.md` の「実行方法」を参照）。
- 設計書（`docs/design/`）が業務ルール・更新仕様の正。実装・テスト・ER は DocSync で照合される（`docs/development/design-sync.md`）。設計書とコードを変えたときは `bash tools/docsync/run.sh expand` と `check` を通すこと。
- WebApi は **Minimal API**（`Endpoints/`、`TypedResults`、XML コメント必須）で実装する。詳細は `docs/architecture/webapi.md` に従うこと。

## ビルド

```bash
dotnet tool restore          # まず必ず（dotnet-ef / dotnet-t4 / dotnet-format / kiota / CycloneDX）
dotnet build AspNetCoreSample.sln
dotnet format                # フォーマットチェック・適用（editorconfig 準拠）
```

- ソリューションに含まれるのは Web 系 + 生成系 + 一部テストのみ。`tests/AspNetCoreSample.Mvc.Container.Test`、`src/CodeGen.Result.Kiota/`、`localstack/`、`src/SpringBoot.Reports/`、`e2e/` はソリューション外。
- Git フック等により push/commit でフルテストが走る（CI 参照）。

## Lint（整形・静的検査）

コミット時は lefthook（`lefthook.yml`）の pre-commit が自動実行される（devcontainer の postCreate で `lefthook install` 済み）。ステージ済みの変更を検知し、**軽い検査のみ**（docsync / markdownlint / 設計書の用語 / `bash -n` / actionlint / NuxtSample prettier）を並列実行して、失敗すればコミットをブロックする。重い検査（`dotnet format` / 文章の textlint）は CI に任せ、手元で回す場合は `lefthook run full`（`.githooks/pre-commit` を実行）を使う。

| ツール | 検知条件 / 対象 | 備考 |
| ------ | ---------------- | ---- |
| `dotnet format --verify-no-changes` | `*.cs` / `.csproj` 等の変更時、ソリューション全体の editorconfig 準拠を検証 | 整形済みリポジトリ前提のため軽量 |
| `tools/docsync/run.sh generate --check` | `docs/design/**` や `Features/**/Shared/*.cs`・初期データの SQL・Nuxt の `constants/generated/` の変更時、エラーコード・状態・権限ポリシーの定数と権限の初期データが設計書の表から生成した内容と一致することを検証 | 直すときは `generate`（生成ファイルは手で編集しない） |
| `tools/docsync/run.sh` | `docs/design/**` や `Features/**`・`er.a5er`・WebApi テスト・Nuxt の画面の変更時、`expand --check`（ssot マーカーと未確定事項の展開）と `check --code-root … --er … --test-root … --screen-root … --openapi … --e2e-root …`（設計書とコード・ER・テスト・画面・E2E の照合）を実行 | 使い方は `docs/development/design-sync.md`。CI の lint ジョブでも同じ引数で実行する |
| `tools/docsync/run.sh ddl --check` | `er.a5er`・PostgreSQL の DDL の変更時、DDL が ER から生成した内容と一致することを検証（外部キーを含む） | 直すときは `--check` を外す（DDL は手で編集しない）。A5:SQL Mk-2 から出力した DDL でもよい |
| `tools/docsync/run.sh schema` | PostgreSQL の DDL・`src/AspNetCoreSample.DataModel/Models/*.cs`・`docs/projects/datamodel.md` の変更時、列名・型・NULL 可否・主キー・索引・論理名が互いに一致することを検証 | 直す順は ER → DDL → EF モデル → 文書（`docs/projects/datamodel.md` の「スキーマの変更」） |
| `src/AspNetCoreSample.DataModel/check-models.sh` | CI のみ。使い捨ての DB に DDL を流して EF モデルを作り直し、コミット済みの内容と一致することを検証 | 直すときは `--write`（手で編集しない） |
| `tools/docsync/run.sh api-list --check` | `docs/**` や `OpenAPI/swagger.json` の変更時、文書の API 一覧が `swagger.json` から生成した内容と一致することと、文書に書かれた API のパスが実在することを検証 | 直すときは `--check` を外す。API を変えたら Debug ビルドで `swagger.json` を更新する（CI が最新かを検査する） |
| `tools/docsync/run.sh identifiers` | 常に。`docs/**` と `AGENTS.md`・`README.md` にバッククォートで書いたコードの識別子とパスが、リポジトリに実在することを検証（改名・削除で文書が古くなるのを防ぐ） | リポジトリにない名前は、文書に `<!-- identifiers:ignore 名前 -->` を書いて除外する |
| `tools/doclinks/related.py` | `docs/**` の変更時、frontmatter の `related:`（正）と本文の「関連文書」箇条書き（生成物）の一致を検査。直すときは `--write` | CI の lint ジョブでも実行。本文のマーカー内は手編集しない |
| `tools/doclinks/check_links.py` | `docs/**` の変更時、`docs/` 全体の相対リンク切れを検査 | 標準ライブラリのみ・高速。CI は `zensical build --strict` で検出（アンカー切れも対象） |
| `tools/doclinks/check_nav.py` | `docs/**` の変更時、文書サイトのメニュー（`.nav.yml`）への追加漏れと、実在しない項目を検査 | 標準ライブラリのみ・高速。CI の lint ジョブでも実行 |
| `actionlint` | `.github/workflows/*.yml` の変更時 | GitHub Actions の構文検証 |
| `pnpm run api:check`（NuxtSample） | `OpenAPI/swagger.json` か生成したコードの変更時、orval で生成した `app/api/generated/` が `swagger.json` から生成した内容と一致することを検証 | 直すときは `pnpm run api:generate`（手で編集しない） |
| `pnpm run typecheck`（NuxtSample） | CI のみ。`vue-tsc` で型を検査する | デモの画面も含めて全体を検査する。除外するファイルはない |
| `prettier --check`（NuxtSample） | `src/NuxtSample/` 配下の変更時、`app/**` を検証 | フロント相当 |
| `markdownlint-cli2` | 変更された `*.md` | 設定は `.markdownlint.json` |
| `textlint` | 変更された日本語を含む `*.md` | 設定は `.textlintrc.json`（preset-ja-technical-writing） |
| `textlint`（設計書の用語） | `docs/design/**`・`tools/textlint/design-terms.yml` の変更時（CI は常に）、`docs/design/` 全体に、使わない言い方（「社員」→「従業員」など）とあいまいな語（「適切に」「速やかに」など）、範囲が決まらない並べ方（「など」「等」「その他」）がないことを検査 | 設定は `.textlintrc.design.json`。語の追加は辞書 `tools/textlint/design-terms.yml` に書く |
| `bash -n` | 変更された `*.sh` | シェル構文 |

- ツールが未インストールの場合はスキップされる（コミットは阻害しない）。正規のゲートは CI（`main.yml` の `lint` ジョブ）+ 必要なら `git commit --no-verify` も可能。ただし CI で必ずチェックされる。
- `textlint` / `markdownlint-cli2` / `cyclonedx-npm` はグローバルには導入せず、**npx 実行時パッケージ**で実行する（CI と同一方式）。pnpm は corepack で有効化する（`NuxtSample/package.json` の `packageManager` でバージョン固定）。
- textlint は日本語文字を含む `*.md` のみ対象（英語文書やライセンスファイルは対象外）。
- 個別に手動で回す場合: `lefthook run pre-commit`（軽量）/ `lefthook run full`（重い検査を含む。ステージ済み前提）。textlint のみ手動実行する場合: `npx --yes -p textlint@14 -p textlint-rule-preset-ja-technical-writing@12 textlint --config .textlintrc.json <file>`。

## テスト

<!-- identifiers:ignore playwright.ps1 -->

```bash
dotnet test tests/DbContainer.Test                      # Postgres コンテナのみ
dotnet test tests/AspNetCoreSample.WebApi.Test            # WebApi 全テスト（Testcontainers で Postgres + Keycloak 起動）
dotnet test tests/AspNetCoreSample.Mvc.Test               # Mvc 実行時検証（Playwright 必要）
dotnet test tests/AspNetCoreSample.Mvc.Container.Test     # Docker ビルド + Mvc テスト
```

- xunit v3（`xunit.v3`、`OutputType=Exe`、global `Using Xunit`）。`ValueTask` 使用。
- `Microsoft.AspNetCore.Mvc.Testing`（`WebApplicationFactory`）+ `Testcontainers.PostgreSql` / `Testcontainers.Keycloak` での統合テスト。
- WebApi テストでは **Verify（差分スナップショット）**使用。`.verified.txt` を変えたら `dotnet test`（自己検証すること）。差分更新は Verify の規約に従う。
- ブラウザ系は `install-playwright.sh` で `dotnet build ... && playwright.ps1 install --with-deps` から実行。

## ローカル起動

```bash
# ミドル（DB/Redis/Keycloak）は devcontainer の docker compose で起動済み想定
dotnet run --project src/AspNetCoreSample.Mvc      # https://localhost:7079
dotnet run --project src/AspNetCoreSample.WebApi    # https://localhost:7036 (OpenAPI JSON /swagger/v1/swagger.json)
dotnet run --project src/AspNetCoreSample.Grpc      # gRPC (ポートは launchSettings 参照)
dotnet run --project src/AspNetCoreSample.AppHost   # Aspire オーケストレータ（Mvc+WebApi+Postgres を一括起動）
```

- 設定値は appsettings*.json（Keycloak / CORS / Policy）参照。接続文字列は `Server=postgresql`, `Redis=redis` 等コンテナ名指定。
- Keycloak realm `Test`（test/test / admin/passwd）、初期ログ存在は `README.md` 参照。

## 主要スクリプト（リポジトリルート）

| スクリプト | 概要 |
| ---------- | ---- |
| `deploy.sh` | Azure へ `az webapp up` で MVC / WebAPI デプロイ |
| `export-cyclonedx.sh` | `dotnet CycloneDX` + trivy で SBOM 出力 |
| `sqldef.sh` | mysqldef / psqldef / mssqldef による now schema 差分適用 |
| `keycloak/*.sh`, `src/AspNetCoreSample.WebApi/keycloak.sh` | Keycloak token 取得などの動作確認 |
| `localstack/command.sh` | LocalStack の S3/CF 動作確認 |
| `worktree-session.sh` | セッションごとに git worktree（`.worktrees/<name>/`、ブランチ `feat/<name>`）を作成し、その中で opencode を起動するラッパー。`--mode tui`（既定・TUI 起動）/ `server`（worktree のみ作成し web UI で開くパスを表示）/ `none`（worktree のみ作成）を指定可能 |
| `e2e/*.sh` | E2E ワークフロー（各 SKILL.md 参照） |

## 監理・フォーマット・規約

- **Analyzers strict**：`Directory.Build.props` で `EnableNETAnalyzers` + `AnalysisLevel=latest-Recommended`、Roslynator。編集後 `dotnet build` で警告を潰すこと。
- **`.editorconfig`**：コードスタイル定義。コメントは日本語前提（既存の日本語コメントを維持）。
- **ログ**：NLog（`NLog.Web.AspNetCore` の `UseNLog`、Fody の `LoggingAttribute` でメソッドログ）。
- **検証**：`FluentValidation` で `AddValidatorsFromAssemblyContaining` + クライアント側アダプタ。
- **DI への static アクセス**：`Logging/ServiceProviderAccessor.cs`（`Initialize(app.Services)`）とする。

## コミット規約（Conventional Commits / 日本語）

- `git commit` は **Conventional Commits** 形式で行う。コミットメッセージは**本文を日本語**で書く。
- 形式: `<type>(<scope>): <日本語の要約>`
- type は以下を使う（feat / fix 以外は将来のメジャーリリースでまとめて整理すること）。
  - `feat:` 新機能
  - `fix:` 不具合修正
  - `refactor:` 仕様を変えないコード整理
  - `docs:` ドキュメント（README / コメント / 設定説明）
  - `chore:` ビルド・ツール・依存の更新など
  - `test:` テストの追加・修正（コードの振る舞いは不変）
- scope は対象ディレクトリ・プロジェクト（例: `mvc` / `webapi` / `worker` / `e2e` / `pipeline` / `i18n`）。不必要な場合は省略可。
- 要約は簡潔に。必要なら本文（`-` 箇条書き）で詳細を追記。「〜の」で終わる名詞的な要約より、動詞で「〜する」/「〜できる」まで書く。
- 例: `feat(webapi): Keycloak のトークン更新 API を追加する`、`fix(mvc): QrCode 通知の再送処理を修正する`、`chore: .NET 9 へ依存を更新する`
- コミット時は `git diff` / `git status` で対象を確認し、意図しないファイルを含めないこと。生成物（SBOM・playwright-report・CodeGen 生成物）等は `--no-verify` でない限りフックに注意する。

## ブランチ・マージ規約

- `main` ブランチへのマージは **Pull Request 経由の merge commit** で行う。fast-forward merge は使用しない。
- ローカルでの `git merge --ff-only` による直接マージは避け、GitHub の UI または `gh pr merge --merge` を使用する。
- ブランチは不要になったら削除する。
- 例外的に hotfix 等で直接 push が必要な場合は、事前に明示的な承認を得ること。

## 作業場所（worktree）

- エージェントは作業を必ず git worktree 上で行い、**メイン worktree（リポジトリ本体のチェックアウト）は触らない**。
- 作業開始前に `worktree-session.sh` などで `.worktrees/<name>/` に worktree（ブランチ `feat/<name>`）を作成し、その中で編集・ビルド・テストを行う。
- 作業が終われば worktree を削除する（`git worktree remove <path>` 等）。メイン worktree に未コミットの変更を残さない。

## 生成物の扱い
- `src/CodeGen/Outputs/**`, `src/CodeGen.Result/**`, `src/CodeGen.Result.Kiota/**` はテスト生成である。テンプレート変更時は再生成して `Outputs` をビルド可能に保つこと。
- 自動生成・生成テンプレート・SBOM・playwright-report は手で編集しない。

## エージェントスキル（opencode 用）

- **自製スキル**（`.agents/skills/`）: このリポジトリ固有のワークフロー。`dotnet-build-test` / `aspnet-run` / `playwright-e2e` / `frontend-ts`。opencode は `.agents/skills` を汎用フォルダとして検知する。
- **公式スキル**（`.agents/skills/`）: `npx skills add`（skills.sh）で導入。
  | スキル | 提供元 | 用途 |
  | ------ | ------ | ---- |
  | dotnet-webapi / configuring-opentelemetry-dotnet | dotnet/skills（.NET チーム公式）の **dotnet-aspnetcore プラグイン** | ASP.NET Core（Web API・OTel） |
  | optimizing-ef-core-queries | dotnet/skills（.NET チーム公式）の dotnet-data プラグイン | EF Core クエリ最適化 |
  | authoring-github-workflows | dotnet/skills（.NET チーム公式） | workflow YAML 検証 |
  | playwright-cli | microsoft/playwright-cli（Playwright 公式） | Playwright CLI によるブラウザ操作・テスト |
- **管理コマンド**（npm ライク）: 追加 `npx skills add <repo> --skill <name> -a opencode`、一覧 `npx skills list`、復元 `npx skills experimental_install`（`skills-lock.json` から）。ここで導入した公式セットは `skills-lock.json` に記録され、**devcontainer の `postCreateCommand.sh` で自動復元される**。ロックファイルは手動編集しない。
- **汎用フォルダ**: `.agents/skills/` は Claude Code / Cursor / Codex / opencode など複数エージェントが読み込む共通フォルダ。リポジトリ固有スキルもここに置くことで全エージェントから利用できる。
- **設定ファイルベースの代替**: 外部スキルは `opencode.json` の `skills.urls` / `skills.paths` でも表記できる（URL/パスで解決）。本リポジトリはファイルコピー方式（`.agents/skills/`）を採用。

## MCP サーバー（opencode 用）

`opencode.json` の `mcp` セクションで定義する。増減時はここに反映する。

| キー | type | 用途 | 前提 |
| ------ | ---- | ---- | ---- |
| `github` | remote | GitHub の issue / PR / code search などを操作（GitHub Copilot MCP） | `GITHUB_PERSONAL_ACCESS_TOKEN` を環境変数に設定（devcontainer では `devcontainer.json` の `containerEnv` で注入、Bearer token で認証） |
| `serena` | local | セマンティック検索 / IDE for Coding Agent の MCP サーバー | `serena start-mcp-server --context ide --project-from-cwd` を `cwd: .` で起動。CLI（`serena-agent`）は `postCreateCommand.sh` が uv で導入する |

- `github` は認証に `GITHUB_PERSONAL_ACCESS_TOKEN` が必要。パスワードや機密情報を設定ファイルに直接書かないこと（環境変数参照のみ）。
- `serena` は初回に index を構築するため、大規模リポジトリでは起動に時間を要することがある。
- 追加例: `opencode.json` の `mcp` に `{ "type": "local", "command": ["...", ...] }` または `{ "type": "remote", "url": "..." }` を追記する。

## CI / Azure

- `main.yml`：push で全テストプロジェクトを CI 実行（コンテナ系は Testcontainers、Docker が必要）。main ブランチでテスト成功時のみ、Mvc（npm ci + vite publish）+ WebApi を `Release/net10.0` で publish → Azure Web Apps へデプロイ。Nuxt（pnpm install + generate）は SWA、Spring (Java) もデプロイ。
- アプリ設定の前提：`WEBSITE_RUN_FROM_PACKAGE=1`、`DOTNET_VERSION=10.0`。
