---
related:
  - path: ../architecture/webapi.md
    note: "Minimal API の実装規則"
  - path: ../projects/webapi.md
    note: "Minimal API プロジェクトの構成と起動"
  - path: token.md
    note: "Keycloak トークン操作"
  - path: keycloak.md
    note: "管理者向けの Keycloak 操作"
  - path: database.md
    note: "`Name` エンティティの CRUD"
---
# Web API 概要

`AspNetCoreSample.WebApi` は以下のエンドポイントを提供します。

## ベース URL

- 開発環境: `https://localhost:7036`
- 本番環境: `https://WebSampleWebApi2024.azurewebsites.net`

## OpenAPI ドキュメント

- OpenAPI JSON（Development のみ）: `/swagger/v1/swagger.json`（OpenAPI 3.1）
- UI は同梱していません。VS Code / Chrome の OpenAPI ビューア拡張で上記 JSON を開いてください
- Debug ビルド時に `src/AspNetCoreSample.WebApi/OpenAPI/swagger.json` が自動生成される

## 認証

全 API エンドポイントは JWT Bearer 認証で保護されています（一部の公開エンドポイントを除く）。

```
Authorization: Bearer <token>
```

トークンは Keycloak から取得します。

## エンドポイント一覧

| メソッド | パス | エンドポイント定義 | 認証 |
| ------- | ---- | ------------- | ---- |
| GET/POST | `/api/Keycloak/*` | `KeycloakEndpoints` | 管理者 |
| POST | `/api/Token/auth` | `TokenEndpoints` | 不要 |
| POST | `/api/Token/refresh` | `TokenEndpoints` | 不要 |
| POST | `/api/Token/revoke` | `TokenEndpoints` | 不要 |
| GET/POST/PUT/DELETE | `/api/DbAccess/*` | `DbAccessEndpoints` | 要 |
| GET/POST | `/api/Simple/*` | `SimpleEndpoints` | 一部不要 |
| POST | `/api/Validation` | `ValidationEndpoints` | 不要 |
| GET | `/api/WeatherForecast` | `WeatherForecastEndpoints` | 不要 |
| POST | `/api/QrCode` | `QrCodeEndpoints` | 不要 |

## エラーレスポンス

エラー時は `WebApiFailResponse` 形式で返却されます。

```json
{
  "message": "エラーメッセージ",
  "errors": {
    "field1": ["エラー詳細1"],
    "field2": ["エラー詳細2"]
  }
}
```

## 多言語対応

`Accept-Language` ヘッダーでレスポンス言語を切り替えられます。

- `ja` - 日本語（デフォルト）
- `en` - 英語

<!-- related:begin -->
<!-- 自動生成: このブロックは frontmatter の related から tools/doclinks/related.py が生成する。手編集禁止（直すときは frontmatter を編集し python3 tools/doclinks/related.py --write） -->
## 関連文書

*この一覧は、このファイル先頭の frontmatter（`related`）から `tools/doclinks/related.py` が自動生成しています。*

- [Web API 処理方式](../architecture/webapi.md) — Minimal API の実装規則
- [Web API](../projects/webapi.md) — Minimal API プロジェクトの構成と起動
- [トークン API](token.md) — Keycloak トークン操作
- [Keycloak 管理 API](keycloak.md) — 管理者向けの Keycloak 操作
- [データベース API](database.md) — `Name` エンティティの CRUD
<!-- related:end -->
