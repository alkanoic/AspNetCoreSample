---
related:
  - path: testing.md
    note: "xunit・Testcontainers・Playwright"
  - path: deployment.md
    note: "Azure Web Apps のデプロイ先と手順"
  - path: build-run.md
    note: "ツール復元・ビルド・起動"
---
# CI/CD パイプライン

GitHub Actions で CI/CD を実行します。ワークフロー定義は `.github/workflows/main.yml` です。

## トリガー

`push` イベントで実行されます。

## ジョブ構成

```mermaid
graph LR
    Lint[lint]
    DB[dbcontainer_test]
    API[webapi_test]
    MVC[mvc_test]
    Playwright[playwright_test]

    Lint
    DB
    API
    MVC
    Playwright

    DB --> DeployMvc[mvc deploy]
    API --> DeployMvc
    MVC --> DeployMvc
    Playwright --> DeployMvc

    DB --> DeployApi[webapi deploy]
    API --> DeployApi
    MVC --> DeployApi
    Playwright --> DeployApi

    DB --> DeployNuxt[nuxt deploy]
    API --> DeployNuxt
    MVC --> DeployNuxt
    Playwright --> DeployNuxt

    DB --> DeploySpring[spring deploy]
    API --> DeploySpring
    MVC --> DeploySpring
    Playwright --> DeploySpring
```

## lint ジョブ

以下の静的解析を実施します。

| ツール | 対象 |
| ------ | ---- |
| `dotnet format --verify-no-changes` | C# ソリューション全体 |
| `prettier --check` | NuxtSample `app/**/*.{ts,vue,css}` |
| `eslint` | NuxtSample |
| `actionlint` | `.github/workflows/main.yml` |
| `markdownlint-cli2` | 変更された `*.md` |
| `textlint` | 変更された日本語 `*.md` |

## テストジョブ

| ジョブ | フレームワーク | 備考 |
| ----- | ------------- | ---- |
| `dbcontainer_test` | .NET 10.0 Release | PostgreSQL Testcontainer |
| `webapi_test` | .NET 10.0 Release | PostgreSQL + Keycloak Testcontainers, Verify |
| `mvc_test` | .NET 10.0 Release | Playwright ブラウザテスト |
| `playwright_test` | .NET 10.0 Release | Mvc / Mvc.Container / SPA + WebApi の Playwright テスト |

## デプロイジョブ

`main` ブランチへの push 時、全テスト成功後に実行されます。

| ジョブ | デプロイ先 | 方式 |
| ----- | ---------- | ---- |
| `mvc` | `WebSampleApp2024` (Azure Web Apps) | `dotnet publish` → `azure/webapps-deploy@v2` |
| `webapi` | `WebSampleWebApi2024` (Azure Web Apps) | `dotnet publish` → `azure/webapps-deploy@v2` |
| `nuxt` | Azure Static Web Apps | `pnpm run generate` → `Azure/static-web-apps-deploy@v1` |
| `spring` | `WebSampleSpring2024` (Azure Web Apps) | Maven ビルド → `azure/webapps-deploy@v2` |

## 必要なシークレット

| シークレット | 用途 |
| ------------ | ---- |
| `MVC_AZURE_WEBAPP_PUBLISH_PROFILE` | MVC アプリのデプロイ |
| `WEBAPI_AZURE_WEBAPP_PUBLISH_PROFILE` | Web API のデプロイ |
| `AZURE_STATIC_WEB_APPS_API_TOKEN` | Nuxt のデプロイ |
| `SPRING_AZURE_WEBAPP_PUBLISH_PROFILE` | Spring Boot のデプロイ |

<!-- related:begin -->
<!-- 自動生成: このブロックは frontmatter の related から tools/doclinks/related.py が生成する。手編集禁止（直すときは frontmatter を編集し python3 tools/doclinks/related.py --write） -->
## 関連文書

*この一覧は、このファイル先頭の frontmatter（`related`）から `tools/doclinks/related.py` が自動生成しています。*

- [テスト](testing.md) — xunit・Testcontainers・Playwright
- [Azure デプロイ](deployment.md) — Azure Web Apps のデプロイ先と手順
- [ビルドと実行](build-run.md) — ツール復元・ビルド・起動
<!-- related:end -->
