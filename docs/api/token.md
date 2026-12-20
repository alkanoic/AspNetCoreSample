---
related:
  - path: overview.md
    note: "ベース URL・エンドポイント一覧"
  - path: keycloak.md
    note: "管理者向けの Keycloak 操作"
  - path: ../projects/webapi.md
    note: "Minimal API プロジェクトの構成と起動"
---
# トークン API

`TokenEndpoints` が提供する Keycloak トークン操作 API です。

## ベースパス

```
/api/Token
```

## エンドポイント

### トークン認証

```
POST /api/Token/auth
```

**リクエスト**:

```json
{
  "userName": "test",
  "password": "test"
}
```

**レスポンス**:

```json
{
  "accessToken": "eyJhbGciOi...",
  "refreshToken": "eyJhbGciOi...",
  "expiresIn": 300,
  "refreshExpiresIn": 1800,
  "tokenType": "Bearer"
}
```

### トークンリフレッシュ

```
POST /api/Token/refresh
```

**リクエスト**:

```json
{
  "refreshToken": "eyJhbGciOi..."
}
```

### トークン失効

```
POST /api/Token/revoke
```

**リクエスト**:

```json
{
  "refreshToken": "eyJhbGciOi..."
}
```

## サービス実装

`ITokenService` / `TokenService` (`src/AspNetCoreSample.WebApi/Services/Keycloak/Token/TokenService.cs`) が Keycloak のトークンエンドポイントとの通信を担当します。

### 設定

```json
{
  "KeycloakOptions": {
    "TokenEndpoint": "http://keycloak:8080/realms/Test/protocol/openid-connect/token",
    "RevokeTokenEndpoint": "http://keycloak:8080/realms/Test/protocol/openid-connect/revoke",
    "ClientId": "test-client",
    "ClientSecret": "********"
  }
}
```

## 動作確認スクリプト

```bash
# トークン取得の動作確認
bash src/AspNetCoreSample.WebApi/keycloak.sh
```

<!-- related:begin -->
<!-- 自動生成: このブロックは frontmatter の related から tools/doclinks/related.py が生成する。手編集禁止（直すときは frontmatter を編集し python3 tools/doclinks/related.py --write） -->
## 関連文書

*この一覧は、このファイル先頭の frontmatter（`related`）から `tools/doclinks/related.py` が自動生成しています。*

- [Web API 概要](overview.md) — ベース URL・エンドポイント一覧
- [Keycloak 管理 API](keycloak.md) — 管理者向けの Keycloak 操作
- [Web API](../projects/webapi.md) — Minimal API プロジェクトの構成と起動
<!-- related:end -->
