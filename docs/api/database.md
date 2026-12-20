---
related:
  - path: overview.md
    note: "ベース URL・エンドポイント一覧"
  - path: ../projects/datamodel.md
    note: "SampleContext と EF Core"
  - path: ../projects/webapi.md
    note: "Minimal API プロジェクトの構成と起動"
  - path: ../architecture/webapi.md
    note: "Minimal API の実装規則"
---
# データベース API

`DbAccessEndpoints` が提供する EF Core を使用した CRUD API です。`Name` エンティティを操作します。

## ベースパス

```
/api/DbAccess
```

## エンティティ

```csharp
public class Name
{
    public int Id { get; set; }
    public string FirstName { get; set; }
    public string LastName { get; set; }
}
```

## エンドポイント

### 一覧取得

```
GET /api/DbAccess
```

**レスポンス**:

```json
[
  {
    "id": 1,
    "firstName": "Taro",
    "lastName": "Yamada"
  }
]
```

### 詳細取得

```
GET /api/DbAccess/{id}
```

### 作成

```
POST /api/DbAccess
```

**リクエスト**:

```json
{
  "firstName": "Hanako",
  "lastName": "Suzuki"
}
```

### 更新

```
PUT /api/DbAccess/{id}
```

### 削除

```
DELETE /api/DbAccess/{id}
```

## データベース

PostgreSQL の `Name` テーブルにマッピングされます。`SampleContext` を通じてアクセスします。

## 認証

全エンドポイントで JWT Bearer 認証が必要です。

<!-- related:begin -->
<!-- 自動生成: このブロックは frontmatter の related から tools/doclinks/related.py が生成する。手編集禁止（直すときは frontmatter を編集し python3 tools/doclinks/related.py --write） -->
## 関連文書

*この一覧は、このファイル先頭の frontmatter（`related`）から `tools/doclinks/related.py` が自動生成しています。*

- [Web API 概要](overview.md) — ベース URL・エンドポイント一覧
- [データモデル](../projects/datamodel.md) — SampleContext と EF Core
- [Web API](../projects/webapi.md) — Minimal API プロジェクトの構成と起動
- [Web API 処理方式](../architecture/webapi.md) — Minimal API の実装規則
<!-- related:end -->
