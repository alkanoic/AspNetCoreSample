---
related:
  - path: webapi.md
    note: "Minimal API の実装規則"
  - path: ../development/setup.md
    note: "前提条件と devcontainer"
  - path: ../development/build-run.md
    note: "ツール復元・ビルド・起動"
---
# アーキテクチャ概要

## 全体構成

```mermaid
graph TB
    subgraph "Azure"
        MvcApp["MVC App<br/>WebSampleApp2024"]
        WebApiApp["Web API<br/>WebSampleWebApi2024"]
        NuxtApp["Nuxt App<br/>Static Web Apps"]
        SpringApp["Spring Boot<br/>WebSampleSpring2024"]
    end

    subgraph "ローカル開発環境"
        AppHost["Aspire AppHost<br/>オーケストレータ"]
        Mvc["MVC (7079)<br/>Razor + Vue/Lit/Htmx"]
        WebApi["Web API (7036)<br/>REST + SignalR"]
        Grpc["gRPC Service"]
        Postgres[("PostgreSQL")]
        Redis[("Redis")]
        Keycloak["Keycloak<br/>認証サーバー"]
    end

    AppHost --> Mvc
    AppHost --> WebApi
    AppHost --> Postgres
    Mvc --> Postgres
    Mvc --> Redis
    Mvc --> Keycloak
    WebApi --> Postgres
    WebApi --> Keycloak
    MvcApp --> Postgres
    WebApiApp --> Postgres
```

## アプリケーション層

### MVC アプリケーション (`AspNetCoreSample.Mvc`)

- ASP.NET Core MVC + Razor ビュー
- Keycloak OIDC 認証（Cookie + OpenID Connect）
- Redis セッション管理
- Web Push API（VAPID）
- SignalR チャット
- フロントエンド: Vue.js、Lit、HTMX、Bootstrap、jQuery、Vite

### Web API (`AspNetCoreSample.WebApi`)

- ASP.NET Core Web API（Minimal API）
- Keycloak JWT Bearer 認証
- 動的認可ポリシー（DB からロール・ポリシーを取得）
- 標準 OpenAPI（Microsoft.AspNetCore.OpenApi）による OpenAPI 定義の生成
- 多言語対応（ja / en）
- FluentValidation による入力検証
- SignalR Hub（QR コードリレー）
- 実装規則は [Web API 処理方式](webapi.md) を参照

### gRPC サービス (`AspNetCoreSample.Grpc`)

- gRPC サーバー（Reflection 有効）
- `GreeterService` - Hello World サンプル

## データ層

### Entity Framework Core

`SampleContext` が PostgreSQL へのデータアクセスを担当します。

| エンティティ | 説明 |
| ------------ | ---- |
| `SampleTable` | メインサンプルテーブル（id, name, int, decimal, date, bit, audit） |
| `MultiTable` | 複合キーテーブル（id + charid） |
| `Name` | 簡易な名前エンティティ |
| `EnumSample` | Enum カラムのデモ |
| `ParentTable` | 親子関係の親テーブル |
| `ChildTable` | 親子関係の子テーブル（FK） |
| `Policy` | 認可ポリシー名 |
| `RolePolicy` | ロールとポリシーのマッピング（複合キー） |

## 認証・認可

```mermaid
sequenceDiagram
    participant Browser
    participant Mvc
    participant WebApi
    participant Keycloak

    Browser->>Mvc: アクセス
    Mvc->>Keycloak: OIDC 認証リダイレクト
    Keycloak-->>Browser: ログインフォーム
    Browser->>Keycloak: 認証情報
    Keycloak-->>Mvc: 認証コード
    Mvc->>Keycloak: トークン交換
    Keycloak-->>Mvc: ID Token / Access Token

    Browser->>WebApi: API リクエスト (JWT)
    WebApi->>Keycloak: JWT 検証
    WebApi-->>Browser: レスポンス
```

- **MVC**: OIDC（Cookie + OpenID Connect）
- **Web API**: JWT Bearer 認証
- **NuxtSample**: keycloak-js（SPA）
- **動的ポリシー**: `CustomAuthorizationPolicyProvider` が DB からポリシーを動的解決

## 処理方式

アプリケーションごとの実装方式と、守るべき規則を定める。新規実装と修正は、この規則へ合わせること。規則を変える場合は、実装と同じ変更で文書も更新する。

| 文書 | 対象 |
| ---- | ---- |
| [Web API 処理方式](webapi.md) | `src/AspNetCoreSample.WebApi/`（Minimal API） |

各 API の仕様は [API ドキュメント](../api/overview.md) を参照する。ここには構成と実装方式だけを書く。

## 横断的関心事

| 関心事 | 実装 |
| ------ | ---- |
| ロギング | NLog（Fody `LoggingAttribute` でメソッドログ） |
| 監視 | OpenTelemetry（Aspire ServiceDefaults） |
| 検証 | FluentValidation（サーバー側 + クライアントアダプタ） |
| DI 静的アクセス | `ServiceProviderAccessor` |
| コード生成 | CodeGen CLI, T4, Kiota |

<!-- related:begin -->
<!-- 自動生成: このブロックは frontmatter の related から tools/doclinks/related.py が生成する。手編集禁止（直すときは frontmatter を編集し python3 tools/doclinks/related.py --write） -->
## 関連文書

*この一覧は、このファイル先頭の frontmatter（`related`）から `tools/doclinks/related.py` が自動生成しています。*

- [Web API 処理方式](webapi.md) — Minimal API の実装規則
- [ローカル開発環境](../development/setup.md) — 前提条件と devcontainer
- [ビルドと実行](../development/build-run.md) — ツール復元・ビルド・起動
<!-- related:end -->
