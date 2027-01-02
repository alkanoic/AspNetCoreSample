---
related:
  - path: ../architecture/webapi.md
    note: "Minimal API の実装規則"
  - path: ../projects/webapi.md
    note: "Minimal API プロジェクトの構成と起動"
  - path: token.md
    note: "Keycloak トークン操作"
  - path: keycloak.md
    note: "Keycloak のユーザー・ロール操作"
  - path: database.md
    note: "`Name` エンティティの一覧取得と登録"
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

認証が必要な API は、JWT Bearer 認証で保護されています。認証と権限ポリシーの要否は、下の一覧の「認証」列を参照してください。

```
Authorization: Bearer <token>
```

トークンは Keycloak から取得します。

## エンドポイント一覧

次の一覧は、OpenAPI 定義（`swagger.json`）から `docsync api-list` が生成します。手で編集しないでください。

<!-- api-list:begin -->

### Simple

| メソッド | パス | 概要 | 認証 |
| -------- | ---- | ---- | ---- |
| GET | `/api/Simple` | 入力値をそのまま返す | 不要 |
| POST | `/api/Simple` | 入力値をそのまま返す（POST） | 不要 |
| POST | `/api/Simple/Exception` | 例外発生時の挙動確認用（常に 500 になる） | 不要 |
| GET | `/api/Simple/Resource` | リソースファイルのローカライズ文字列を返す | 不要 |

### QrCode

| メソッド | パス | 概要 | 認証 |
| -------- | ---- | ---- | ---- |
| POST | `/api/QrCode` | QRコードのデータを接続中の全クライアントへ通知する | 不要 |

### Validation

| メソッド | パス | 概要 | 認証 |
| -------- | ---- | ---- | ---- |
| POST | `/api/Validation` | FluentValidation による入力検証の動作確認 | 不要 |

### WeatherForecast

| メソッド | パス | 概要 | 認証 |
| -------- | ---- | ---- | ---- |
| GET | `/api/WeatherForecast` | 今後 5 日分のランダムな天気予報を返す | 不要 |
| POST | `/api/WeatherForecast` | 受け取った天気予報をそのまま返す | 不要 |

### Token

| メソッド | パス | 概要 | 認証 |
| -------- | ---- | ---- | ---- |
| POST | `/api/Token/Auth` | Keycloakによる認証を行う | 不要 |
| POST | `/api/Token/RefreshToken` | RefreshTokenを使用してAccessTokenを更新する | 不要 |
| POST | `/api/Token/RevokeToken` | RefreshTokenを無効化する | 不要 |

### TokenTest

| メソッド | パス | 概要 | 認証 |
| -------- | ---- | ---- | ---- |
| GET | `/api/TokenTest/Sample` | 認証済みユーザーであれば呼び出せる | 要 |
| GET | `/api/TokenTest/SampleUser` | User ポリシーを満たすユーザーのみ呼び出せる | 要（ポリシー `User`） |
| GET | `/api/TokenTest/SampleAdmin` | Admin ポリシーを満たすユーザーのみ呼び出せる | 要（ポリシー `Admin`） |

### DbAccess

| メソッド | パス | 概要 | 認証 |
| -------- | ---- | ---- | ---- |
| GET | `/api/DbAccess` | Name の一覧を取得する | 不要 |
| POST | `/api/DbAccess` | Name を登録する | 不要 |

### Keycloak

| メソッド | パス | 概要 | 認証 |
| -------- | ---- | ---- | ---- |
| GET | `/api/Keycloak/FetchUser` | ユーザー情報を取得 | 要（ポリシー `Admin`） |
| POST | `/api/Keycloak/CreateUser` | ユーザーを作成する | 要（ポリシー `Admin`） |
| POST | `/api/Keycloak/CreateUserAdmin` | ユーザーを作成する（自己登録デモ用・認証不要） | 不要 |
| PUT | `/api/Keycloak/UpdateUser` | ユーザー情報を更新する | 要（ポリシー `Admin`） |
| PUT | `/api/Keycloak/UpdateUserByUsername` | ユーザー名でユーザー情報を更新する | 要（ポリシー `Admin`） |
| PUT | `/api/Keycloak/ChangePassword` | ユーザーのパスワードを変更する | 要（ポリシー `Admin`） |
| PUT | `/api/Keycloak/ChangePasswordByUsername` | ユーザー名でユーザーのパスワードを変更する | 要（ポリシー `Admin`） |
| PUT | `/api/Keycloak/ResetPasswordByEmail` | ユーザーのパスワードをリセットするためのメールを送信 | 要（ポリシー `Admin`） |
| PUT | `/api/Keycloak/ResetPasswordByEmailByUsername` | ユーザー名でパスワードをリセットするためのメールを送信 | 要（ポリシー `Admin`） |
| DELETE | `/api/Keycloak/DeleteUser/{userId}` | ユーザーを削除する | 要（ポリシー `Admin`） |
| DELETE | `/api/Keycloak/DeleteUserByUsername/{username}` | ユーザー名でユーザーを削除する | 要（ポリシー `Admin`） |
| GET | `/api/Keycloak/FetchRoles` | Realmに登録されているロール一覧を取得 | 要（ポリシー `Admin`） |
| GET | `/api/Keycloak/FetchUserRoleMappings` | ユーザーに登録されているロール一覧を取得 | 要（ポリシー `Admin`） |
| POST | `/api/Keycloak/AddUserRoleMapping` | ユーザーにロールをアタッチする | 要（ポリシー `Admin`） |
| DELETE | `/api/Keycloak/DeleteUserRoleMapping` | ユーザーからロールをデタッチする | 要（ポリシー `Admin`） |
| GET | `/api/Keycloak/FetchClients` | Client一覧を取得する | 要（ポリシー `Admin`） |
| GET | `/api/Keycloak/FetchClient` | ClientをClientIdで検索して取得する | 要（ポリシー `Admin`） |
| GET | `/api/Keycloak/FetchClientRoles` | Client-Roleの一覧を取得する | 要（ポリシー `Admin`） |
| GET | `/api/Keycloak/FetchUserClientRoles` | ユーザーに紐づくClient-Roleを取得する | 要（ポリシー `Admin`） |
| POST | `/api/Keycloak/AddUserClientRoleMappings` | ユーザーにClient-Roleをアタッチする | 要（ポリシー `Admin`） |
| DELETE | `/api/Keycloak/DeleteUserClientRoleMapping` | ユーザーからClient-Roleをデタッチする | 要（ポリシー `Admin`） |

### Me

| メソッド | パス | 概要 | 認証 |
| -------- | ---- | ---- | ---- |
| GET | `/api/me/permissions` | ログインユーザーの権限を取得する（画面のボタンの活性を決めるため） | 要 |

### Employees

| メソッド | パス | 概要 | 認証 |
| -------- | ---- | ---- | ---- |
| GET | `/api/employees` | OP-EMP-011 一覧取得 | 要（ポリシー `Employee.Manage`） |
| POST | `/api/employees` | OP-EMP-001 登録 | 要（ポリシー `Employee.Manage`） |
| GET | `/api/employees/{id}` | OP-EMP-010 詳細取得 | 要（ポリシー `Employee.Manage`） |
| PUT | `/api/employees/{id}` | OP-EMP-002 変更 | 要（ポリシー `Employee.Manage`） |
| POST | `/api/employees/{id}/link-user` | OP-EMP-003 ユーザーの結び付け | 要（ポリシー `Employee.Manage`） |
| POST | `/api/employees/{id}/unlink-user` | OP-EMP-004 結び付けの解除 | 要（ポリシー `Employee.Manage`） |

### WorkSchedules

| メソッド | パス | 概要 | 認証 |
| -------- | ---- | ---- | ---- |
| GET | `/api/work-schedules` | OP-WRK-011 一覧取得 | 要 |
| POST | `/api/work-schedules` | OP-WRK-001 登録 | 要（ポリシー `WorkSchedule.Register`） |
| GET | `/api/work-schedules/{id}` | OP-WRK-010 詳細取得 | 要 |
| PUT | `/api/work-schedules/{id}` | OP-WRK-002 変更 | 要 |
| POST | `/api/work-schedules/{id}/confirm` | OP-WRK-003 確定 | 要（ポリシー `WorkSchedule.Confirm`） |
| POST | `/api/work-schedules/{id}/unconfirm` | OP-WRK-004 確定解除 | 要（ポリシー `WorkSchedule.Unconfirm`） |

### WorkActuals

| メソッド | パス | 概要 | 認証 |
| -------- | ---- | ---- | ---- |
| GET | `/api/work-actuals` | OP-WRK-111 一覧取得 | 要 |
| POST | `/api/work-actuals` | OP-WRK-101 登録 | 要 |
| GET | `/api/work-actuals/{id}` | OP-WRK-110 詳細取得（予定との対比） | 要 |
| PUT | `/api/work-actuals/{id}` | OP-WRK-102 変更 | 要 |
| POST | `/api/work-actuals/{id}/confirm` | OP-WRK-103 確定 | 要（ポリシー `WorkActual.Confirm`） |
| POST | `/api/work-actuals/{id}/unconfirm` | OP-WRK-104 確定解除 | 要（ポリシー `WorkActual.Unconfirm`） |

<!-- api-list:end -->

## エラーレスポンス

`/api/Token` と `/api/Keycloak` のエラーは `WebApiFailResponse` 形式で返却されます。そのほかの API のエラー形式は、OpenAPI 定義を参照してください。

```json
{
  "success": false,
  "errorMessage": "エラーメッセージ",
  "errors": [
    { "propertyName": "field1", "errorMessage": "エラー詳細1" },
    { "propertyName": "field2", "errorMessage": "エラー詳細2" }
  ]
}
```

## 多言語対応

`Accept-Language` ヘッダーでレスポンス言語を切り替えられます。

- `ja` - 日本語（デフォルト）
- `en` - 英語

<!-- related:begin auto-generated by tools/doclinks/related.py -->
## 関連文書

- [Web API 処理方式](../architecture/webapi.md) — Minimal API の実装規則
- [Web API](../projects/webapi.md) — Minimal API プロジェクトの構成と起動
- [トークン API](token.md) — Keycloak トークン操作
- [Keycloak 管理 API](keycloak.md) — Keycloak のユーザー・ロール操作
- [データベース API](database.md) — `Name` エンティティの一覧取得と登録
<!-- related:end -->
