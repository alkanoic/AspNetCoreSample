---
related:
  - path: ssot/aggregates/AGG-WRK-001_勤務予定.md
    note: "業務ルール・更新仕様の正"
  - path: ssot/aggregates/AGG-WRK-002_勤務実績.md
    note: "勤務予定を参照する勤務実績の塊"
  - path: screens/SCR-WRK-010_勤務予定登録.md
    note: "操作の仕様を展開した画面設計"
  - path: ../architecture/webapi.md
    note: "Minimal API の実装規則"
---
# 設計書サンプル(塊→操作→画面)

## 構成

- `ssot/aggregates/` : 塊(AGG)ごとの設計書。**業務ルールとデータ更新仕様の唯一の正**
- `screens/` : 画面設計書。操作IDを参照するだけ(ssotマーカーで展開)

## 規約

- ID: `AGG-xxx-nnn`(塊) / `OP-xxx-nnn`(操作) / `DT-xxx-nnn`(ディシジョンテーブル) / `SCR-xxx-nnn`(画面)
- 列情報(型・長さ・NULL・論理名)は書かない。A5M2(ER)が正。テーブル名で参照する
- 操作は更新系・参照系を同じ「操作」として並べる(参照系は「取得内容」表)
- 操作の節を固定する: `#### 業務ルール` / `#### データ更新仕様`(参照系の場合 `#### 取得内容`) / `#### 事後条件・排他`
- 画面側のマーカー展開部分は手編集禁止(DocSyncが上書き)
- 仮定: テーブル名・操作内容はサンプル用の仮のもの
- 状態名は各塊の状態遷移図を正とし、状態マスタのテーブルは設けない。コードの状態定数は `<summary>` に状態名を書き、DocSync が状態遷移図と照合する
- コード未実装の塊は、設計書の front matter に `code-status: planned` を書く。DocSync はその塊のコードフォルダ・エラーコード・状態の検査を省く。実装したら削除する
- 未確定の事項は、該当する塊の設計書の `## 未確定事項` 表(ID / 内容 / 影響する操作 / 状態)に `OPEN-xxx-nnn` で書く。本文とコードからは ID で参照し、確定したら表の行ごと削除する。DocSync が書式・参照・影響する操作の実在を検査する

## マーカー書式

```markdown
<!-- ssot:begin OP-WRK-001#業務ルール -->
<!-- ssot:end -->
```

参照先は「操作ID#節名」とする。DocSync が AGG ファイル内の `### OP-...` と `#### 節` を索引化して展開する。

## 未確定事項の一覧

<!-- docsync:open-items:begin -->
| ID | 内容 | 影響する操作 | 設計書 |
|---|---|---|---|
| OPEN-WRK-001 | 状態の DB 保存値。状態名は状態遷移図を正とし、状態マスタのテーブルは設けない。保存値は仮に Draft / Confirmed とする | OP-WRK-001〜004 | [AGG-WRK-001](ssot/aggregates/AGG-WRK-001_勤務予定.md) |
| OPEN-WRK-002 | 予定登録権限の判定方式(権限の持ち方)。現状は認証済みであることのみを要求する | OP-WRK-001 | [AGG-WRK-001](ssot/aggregates/AGG-WRK-001_勤務予定.md) |
<!-- docsync:open-items:end -->

(上記は `docsync expand` が各設計書の表から自動生成する。手編集禁止)

## 設計書一覧

- [AGG-WRK-001 勤務予定](ssot/aggregates/AGG-WRK-001_勤務予定.md)
- [AGG-WRK-002 勤務実績](ssot/aggregates/AGG-WRK-002_勤務実績.md)
- [SCR-WRK-010 勤務予定の登録画面](screens/SCR-WRK-010_勤務予定登録.md)

<!-- related:begin -->
<!-- 自動生成: このブロックは frontmatter の related から tools/doclinks/related.py が生成する。手編集禁止（直すときは frontmatter を編集し python3 tools/doclinks/related.py --write） -->
## 関連文書

*この一覧は、このファイル先頭の frontmatter（`related`）から `tools/doclinks/related.py` が自動生成しています。*

- [AGG-WRK-001 勤務予定](ssot/aggregates/AGG-WRK-001_勤務予定.md) — 業務ルール・更新仕様の正
- [AGG-WRK-002 勤務実績](ssot/aggregates/AGG-WRK-002_勤務実績.md) — 勤務予定を参照する勤務実績の塊
- [SCR-WRK-010 勤務予定の登録画面](screens/SCR-WRK-010_勤務予定登録.md) — 操作の仕様を展開した画面設計
- [Web API 処理方式](../architecture/webapi.md) — Minimal API の実装規則
<!-- related:end -->
