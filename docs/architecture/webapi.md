---
related:
  - path: index.md
    note: "全体構成図"
  - path: ../projects/webapi.md
    note: "Minimal API プロジェクトの構成と起動"
  - path: ../api/overview.md
    note: "ベース URL・エンドポイント一覧"
---
# Web API 処理方式

[アーキテクチャ概要](index.md) のうち、`src/AspNetCoreSample.WebApi/` の実装規則を定める。Controller は使わず、Minimal API で実装する。

## 方針

| 項目 | 規則 |
| ---- | ---- |
| API 方式 | Minimal API（`MapGroup` + ハンドラーメソッド）。`ControllerBase` / `[ApiController]` は使わない |
| 戻り値 | `TypedResults` と `Results<...>`。`IResult` / `Results.*` は使わない |
| 入力検証 | FluentValidation（`IValidator<T>` を注入） |
| OpenAPI | 標準の `Microsoft.AspNetCore.OpenApi`（OpenAPI 3.1）。NSwag は使わない |
| ドキュメント | ハンドラーの XML コメントを OpenAPI に反映する |
| ログ | NLog。メソッドログは `[Logging]`（Fody） |

## 1. ファイル構成と登録

エンドポイントは機能単位で `Endpoints/` に 1 ファイルずつ置く。

```text
Endpoints/
  EndpointExtensions.cs        # MapAllEndpoints()（登録の集約）
  <機能>Endpoints.cs            # Map<機能>Endpoints() とハンドラー
```

- クラス名は `<機能>Endpoints`、登録メソッドは `Map<機能>Endpoints` とする。
- 登録は `EndpointExtensions.MapAllEndpoints()` に 1 行追加する。`Program.cs` には追加しない（他ブランチとの競合を避けるため）。
- `ILogger<T>` や `IStringLocalizer<T>` のカテゴリに static クラスは指定できない。マーカー型（`sealed class <名前>Marker`）を同じファイルに置く。

### 業務機能（`Features/`）

縦割りの業務機能は `Features/<機能>/<機能>Endpoints.cs` に置く。規則は `Endpoints/` の場合と同様に扱う。

- 登録は同じく `MapAllEndpoints()` に追加する。
- 業務エラーの HTTP 変換は、MVC の例外フィルターではなく `IEndpointFilter`（例: `WorkScheduleExceptionEndpointFilter`）で行い、グループに `AddEndpointFilter` で付ける。
- フィルターが返す 404 / 409 / 422 は戻り値の型に現れないため、グループの `WithMetadata(new ProducesResponseTypeMetadata(...))` で OpenAPI に宣言する。
- `Features/` の型は `Microsoft.AspNetCore.Mvc` に依存してはならない（`FeatureArchitectureTest` が検査する）。複合型のクエリは `[AsParameters]` で受ける。

## 2. ルーティング

```csharp
var group = app.MapGroup("/api/Simple").WithTags("Simple");
group.MapGet("/", Get).WithName("Simple_Get");
```

- パスは `/api/<機能>[/<操作>]` とし、大文字小文字は従来の表記に合わせる。
- `WithTags("<機能>")` を必ず付ける。
- `WithName("<機能>_<ハンドラー名>")` を必ず付ける。この値が OpenAPI の operationId となり、生成クライアントのメソッド名に使われる。名前を変えるとクライアントが壊れるため、既存の値は変えない。
- 登録は method group で渡す。ラムダは使わない（XML コメントが取り込まれないため）。

## 3. ハンドラー

- ハンドラーは `internal static` メソッドとする。`private` は XML コメントが取り込まれないため使わない。
- 単体テストから直接呼ぶ場合は `public static` とする。
- サービス・ロガー・`CancellationToken` は引数で受け取る。コンストラクタ注入は使わない。
- 入力は次のとおり受ける。
  - 複合型は本文（JSON）から受ける。`GET` 以外では暗黙に本文として扱われる。
  - `DELETE` で本文を受ける場合は `[FromBody]` を明示する（暗黙の推論は無効）。
  - 単純型はクエリまたはパスから受ける。非 null の型は必須として扱われ、欠けると 400 になる。
- `[Logging]` を付けるハンドラーに DI サービスを引数で渡してはならない。引数がそのままログに出力されるためである。`DbContext` を使う場合は `DbAccessHandler` のようにコンストラクタ注入のクラスへ処理を委譲し、ハンドラーは薄い static メソッドにする。

## 4. 戻り値

ステータスごとに `TypedResults` を返し、戻り値の型で返しうる結果をすべて宣言する。宣言した型が OpenAPI のレスポンス定義になる。

```csharp
internal static async Task<Results<Ok<TokenResponse>, BadRequest<WebApiFailResponse>>> Auth(...)
```

| 状況 | 戻り値 |
| ---- | ------ |
| 成功（本文あり） | `Ok<T>`（登録は `Created<T>`） |
| 成功（本文なし） | `Ok` |
| 入力検証エラー | `BadRequest<WebApiFailResponse>`（既存の `Validation` / `DbAccess` は `BadRequest<List<ValidationError>>`） |
| 認証エラー | `UnauthorizedHttpResult` |
| サーバーエラー | `InternalServerError<T>` |

- `Results<...>` の型引数は最大 6 個までである。超える場合は設計を見直す。
- 型引数はコード上で互いに異なる型にする。同じ型を 2 回宣言すると、コンパイルエラーになる。
- 認証必須のグループでは `ProducesResponseTypeMetadata` で 401 を宣言する（`UnauthorizedHttpResult` だけでは OpenAPI に出ないため）。
- ポリシーで制御する操作（`RequireAuthorization("<ポリシー名>")`）は、同様に 403 も宣言する。

## 5. 入力検証

- 検証は FluentValidation で行う。`IValidator<T>` を引数で受け取り、`ValidateAsync` を呼ぶ。
- 検証エラーは `new WebApiFailResponse(validationResult)` を 400 で返す。
- 検証クラスは `AddValidatorsFromAssemblyContaining` で一括登録されるため、`Program.cs` への個別登録は不要である。
- 勤務の時刻は `WorkTime` で受け渡す。JSON では `HH:mm` の文字列で、翌日の時刻は 24 時を超えて書く（翌 5:00 は `29:00`）。秒は書けない。データベースには、勤務日の 0:00 からの分数で保存する。

## 6. 例外処理

| 機能 | 方式 |
| ---- | ---- |
| Keycloak 管理 API | `ValidateAndRun` / `Run` で共通化する。`UnauthorizedAccessException` は 401、`InvalidDataException` は 400、それ以外は 500（`WebApiFailResponse`）とする |
| Token | 例外をすべて捕捉して警告ログを出し、400（`WebApiFailResponse`）とする |
| 勤務予定・勤務実績・従業員 | 機能ごとの例外フィルター（`WorkScheduleExceptionEndpointFilter` / `WorkActualExceptionEndpointFilter` / `EmployeeExceptionEndpointFilter`）で変換する。対応は下の表のとおり |
| その他 | 捕捉しない。未処理の例外は 500 になる（`Simple/Exception` はこの挙動の確認用） |

設計書に書いたエラーは、次の HTTP の応答にする。

| 設計書の書き方 | HTTP の応答 |
| -------------- | ----------- |
| 権限エラー | 403（本文なし） |
| 対象なしのエラー | 404（コードは `NOT_FOUND`） |
| 排他エラー（楽観排他の不一致。`WRK-E011`・`WRK-E111`・`EMP-E010`） | 409（業務エラーコードとメッセージ） |
| 上記以外の業務エラー | 422（業務エラーコードとメッセージ） |

- 本文の形式の誤り（例: 勤務の時刻が `HH:mm` でない）は、業務エラーではなく 400 になる。画面が送る前に確かめる。
- 例外のメッセージを応答に含めない。内部情報を漏らさないためである。
- 想定外の例外は `LogError`、想定内の入力不正は `LogWarning` で記録する。

## 7. 認証・認可

- 認証必須の機能は `MapGroup(...).RequireAuthorization()` でグループ単位に指定する。
- 例外的に匿名にする操作は `.AllowAnonymous()` を付ける。
- ロールごとの制御は `.RequireAuthorization("<ポリシー名>")` とする。ポリシーは `CustomAuthorizationPolicyProvider` が DB から動的に解決する。
- 本人の従業員のデータだけに限る操作は、`EmployeeScopeResolver` で対象の範囲を求め、Handler か Query に渡す。更新系は `EmployeeScopeGuard` で確認し、範囲外なら 403 にする。一覧は、範囲内の行だけに絞り込む。
- 本人かどうかは、`employee` テーブルの `login_user_name` とログインユーザー名の一致で判断する。`retirement_date` を過ぎた従業員は、本人として扱わない。退職したかどうかの判定は `EmployeeRetirement` にまとめる。
- 画面は、ログインユーザーの権限を `GET /api/me/permissions` で取得し、押せないボタンを非活性にする。登録画面で、最初に選ばれている従業員にも使う。応答は、満たすポリシーの名前と、本人の従業員の ID・番号・氏名である。
- `[Authorize]` 属性は使わない。
- 操作した人のユーザー名は `ClaimsPrincipal` の `Identity.Name` から取得する。`Program.cs` の `NameClaimType` で、Keycloak のトークンの `preferred_username` を割り当てている。
- ユーザー名を保存する列は、Keycloak の上限に合わせて `varchar(255)` にする。
- アクセストークンを Keycloak API に引き回す場合は `Authorization` ヘッダーから取得する。

## 8. XML コメント

ハンドラーには XML コメントを必ず書く。内容は OpenAPI の `summary`、パラメータ説明、レスポンス説明に反映される。

```csharp
/// <summary>ユーザー情報を取得</summary>
/// <param name="username">ユーザー名</param>
/// <returns>成功時は 200。入力不正は 400、認証エラーは 401、その他は 500</returns>
internal static Task<Results<...>> FetchUser(string username, ...)
```

- `<summary>` は必須とする。
- API の入力となる引数（クエリ・パス・本文）は `<param>` を書く。
- サービス・ロガー・`HttpContext` などの注入引数は書かない（`CS1573` は csproj で抑止している）。
- `CancellationToken` の `<param>` は書かない。書くと、リクエスト本文の説明に「CancellationToken」と出力される不具合を避けるためである。
- 説明は日本語で書く。

## 9. OpenAPI

- 登録は `AddOpenApi("v1", ...)`、公開は `MapOpenApi("/swagger/{documentName}/swagger.json")`（Development のみ）とする。従来の URL `/swagger/v1/swagger.json` を維持する。
- UI は同梱しない。VS Code や Chrome の拡張で JSON を開く。
- Debug ビルドで `OpenAPI/swagger.json` が自動生成される。手で編集しない。変更があればコミットに含める。
- JWT セキュリティスキーム・`[Authorize]` 相当のセキュリティ要件・`Accept-Language` ヘッダーは、`OpenApiTransformers/` のトランスフォーマーで付与する。個別の操作に重複して書かない。

## 10. 多言語対応

- ロケールは `Accept-Language` ヘッダー、クエリ文字列、Cookie で切り替える（`ja` / `en`、既定は `ja`）。
- リソースは `Resources/` に置く。ファイル名は `Endpoints.<名前>Resource.resx` とし、同名のマーカー型（例: `SimpleResource`）を `IStringLocalizer<T>` に指定する。

## 11. テスト

- 純粋な処理（トークンテストなど）は、ハンドラーを直接呼ぶ単体テストで検証する。
- HTTP を通す検証は `WebApplicationFactoryFixture<Program>`（Testcontainers の Postgres と Keycloak）を使う統合テストで行う。
- テストのクラス名は `<機能>EndpointsTest` とする。
- 変更後は `dotnet test tests/AspNetCoreSample.WebApi.Test` を実行して全件通ることを確認する。

## 12. エンドポイント追加の手順

1. `Endpoints/<機能>Endpoints.cs` を作成し、`Map<機能>Endpoints` と `internal static` のハンドラーを実装する。
2. `MapGroup` / `WithTags` / `WithName` を設定する。
3. 戻り値を `Results<...>` で宣言し、XML コメントを書く。
4. 認証が必要なら `RequireAuthorization()` を付ける。
5. `EndpointExtensions.MapAllEndpoints()` に 1 行追加する。
6. `dotnet build` で `OpenAPI/swagger.json` を再生成し、`summary` とレスポンスの型が出ていることを確認する。
7. テストを追加し、`dotnet format` と `dotnet test` を実行する。

## 13. 禁止事項

- Controller・`[ApiController]`・`[Authorize]` 属性の追加。
- `Results.*`、`IResult` 戻り値、`IActionResult` の使用。
- ラムダ・`private` メソッドによるハンドラー定義。
- `Program.cs` へのエンドポイント登録の直書き。
- 既存の operationId（`WithName`）の変更。
- `OpenAPI/swagger.json` の手編集。
- `[Logging]` を付けたハンドラーへの `DbContext` などの DI サービスの引数渡し。

<!-- related:begin auto-generated by tools/doclinks/related.py -->
## 関連文書

- [アーキテクチャ概要](index.md) — 全体構成図
- [Web API](../projects/webapi.md) — Minimal API プロジェクトの構成と起動
- [Web API 概要](../api/overview.md) — ベース URL・エンドポイント一覧
<!-- related:end -->
