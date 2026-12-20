---
related:
  - path: ../architecture/webapi.md
    note: "Minimal API の実装規則"
  - path: ../api/overview.md
    note: "ベース URL・エンドポイント一覧"
  - path: datamodel.md
    note: "SampleContext と EF Core"
---
# Web API

`AspNetCoreSample.WebApi` は RESTful API を提供する ASP.NET Core Minimal API アプリケーションです。実装規則は [Web API 処理方式](../architecture/webapi.md) を参照してください。

## 起動

```bash
dotnet run --project src/AspNetCoreSample.WebApi
# https://localhost:7036
# OpenAPI JSON: https://localhost:7036/swagger/v1/swagger.json
```

## エンドポイント一覧

| エンドポイント定義（`Endpoints/`） | パス | 説明 |
| ---------------------------------- | ---- | ---- |
| `KeycloakEndpoints` | `/api/Keycloak` | Keycloak 管理 API（ユーザー CRUD、ロール、クライアント、パスワード管理） |
| `TokenEndpoints` | `/api/Token` | Keycloak トークン認証・リフレッシュ・失効 |
| `TokenTestEndpoints` | `/api/TokenTest` | トークンテストエンドポイント |
| `DbAccessEndpoints` | `/api/DbAccess` | EF Core CRUD（`Name` エンティティ） |
| `SimpleEndpoints` | `/api/Simple` | 簡易 I/O、多言語対応デモ |
| `ValidationEndpoints` | `/api/Validation` | FluentValidation デモ |
| `WeatherForecastEndpoints` | `/api/WeatherForecast` | 標準 Weather Forecast API |
| `QrCodeEndpoints` | `/api/QrCode` | SignalR QR コードリレー |

## 認証・認可

### JWT Bearer 認証

```csharp
builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
}).AddJwtBearer(options =>
{
    options.Authority = keycloakOptions.Authority;
    options.Audience = keycloakOptions.Audience;
    options.RequireHttpsMetadata = false;
});
```

### 動的認可ポリシー

`CustomAuthorizationPolicyProvider` が DB の `Policy` / `RolePolicy` テーブルからポリシーを動的に解決します。

- `PolicyService` が定期的にポリシーキャッシュをリフレッシュ
- リフレッシュ間隔は `PolicyOptions:RefreshPolicyTimeSpan` で設定（デフォルト 1 分）

## CORS

以下のオリジンからのクロスオリジンリクエストを許可します。

- `http://localhost:5173`（Vite dev server）
- `https://localhost:7079`（MVC アプリ）
- `http://localhost:3000`（Nuxt dev server）
- `CorsOptions:MvcUrl`（設定値）

## 多言語対応

`Accept-Language` ヘッダー、クエリ文字列、Cookie でロケールを切り替えます。

- サポート言語: `ja`, `en`
- デフォルト: `ja`
- リソースファイル: `Resources/`

## OpenAPI

標準の `Microsoft.AspNetCore.OpenApi` で OpenAPI ドキュメントを生成します。

- OpenAPI JSON: `/swagger/v1/swagger.json`（Development のみ。UI は無し。OpenAPI 3.1）
- Debug ビルド時に `Microsoft.Extensions.ApiDescription.Server` が `OpenAPI/swagger.json` を出力
- JWT 認証スキームを含むセキュリティ定義（`OpenApiTransformers/JwtSecurityTransformers.cs`）
- `Accept-Language` ヘッダーパラメータのトランスフォーマー

## SignalR Hub

`QrCodeHub` (`/qrcodeHub`) が QR コードデータのリアルタイムリレーを担当します。

## 依存サービス

| サービス | 接続先 |
| -------- | ------ |
| PostgreSQL | `Server=postgresql` |
| Keycloak | `http://keycloak:8080` |

<!-- related:begin -->
<!-- 自動生成: このブロックは frontmatter の related から tools/doclinks/related.py が生成する。手編集禁止（直すときは frontmatter を編集し python3 tools/doclinks/related.py --write） -->
## 関連文書

*この一覧は、このファイル先頭の frontmatter（`related`）から `tools/doclinks/related.py` が自動生成しています。*

- [Web API 処理方式](../architecture/webapi.md) — Minimal API の実装規則
- [Web API 概要](../api/overview.md) — ベース URL・エンドポイント一覧
- [データモデル](datamodel.md) — SampleContext と EF Core
<!-- related:end -->
