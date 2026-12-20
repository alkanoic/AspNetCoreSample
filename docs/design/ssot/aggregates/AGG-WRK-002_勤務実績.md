---
id: AGG-WRK-002
name: 勤務実績
root: WORK_ACTUAL
code: Features/WorkActuals
code-status: planned
related:
  - path: ../../index.md
    note: "ID 規約・マーカー書式・未確定事項の一覧"
  - path: AGG-WRK-001_勤務予定.md
    note: "業務ルール・更新仕様の正"
  - path: ../../../architecture/webapi.md
    note: "Minimal API の実装規則"
---
# AGG-WRK-002 勤務実績

## 目的
従業員の日別の勤務実績(実際の勤務時間帯)を登録・変更・確定する単位。
勤務予定([AGG-WRK-001](AGG-WRK-001_勤務予定.md))とは**別の塊**とし、予定を参照するのみで更新しない。

## 構成一覧
| テーブル | 役割 | 多重度 | 備考 |
|---|---|---|---|
| WORK_ACTUAL | ルート | 1 | 従業員×勤務日で一意 |
| WORK_ACTUAL_DETAIL | 子(実績時間帯) | 0..n | 全置換で更新 |
| WORK_SCHEDULE | 他塊参照 | 0..1 | 差異判定用。更新しない |
| EMPLOYEE | 他塊参照 | 1 | 存在検証・氏名取得のみ |

## 予定との関係
- 実績は予定が**なくても**登録できる(予定外勤務)。予定がある場合は差異区分を算出する(DT-WRK-101)。
- 予定が確定解除されても既存実績は影響を受けない(解除自体を WRK-E014 で禁止)。

## 状態遷移
```mermaid
stateDiagram-v2
    [*] --> 入力中: OP-WRK-101 登録
    入力中 --> 入力中: OP-WRK-102 変更
    入力中 --> 確定: OP-WRK-103 確定
```

## 操作

### OP-WRK-101 登録
#### 業務ルール
- 判定: DT-WRK-101(差異区分)
- エラーコードとメッセージ

| コード | メッセージ |
|---|---|
| WRK-E101 | 開始時刻は終了時刻より前にしてください |
| WRK-E102 | 同一従業員・勤務日の実績が既に存在します |
| WRK-E103 | 明細の時間帯が重複しています |

**DT-WRK-101 差異区分の判定**

| 予定あり | 実績の勤務時間 vs 予定 | 差異区分 |
|---|---|---|
| N | - | 予定外 |
| Y | 一致 | なし |
| Y | 実績が長い | 超過 |
| Y | 実績が短い | 不足 |
| Y | 時間帯のずれのみ(総時間同じ) | 時間帯差異 |

#### データ更新仕様
| テーブル | 操作 | 内容 |
|---|---|---|
| WORK_ACTUAL | INSERT | 採番、状態=入力中、差異区分を設定 |
| WORK_ACTUAL_DETAIL | INSERT | 入力明細を全件 |
| WORK_SCHEDULE | SELECT | 差異判定用(確定済みの予定のみ対象) |
| EMPLOYEE | SELECT | 存在検証のみ |

#### 事後条件・排他
- 一意制約違反は WRK-E102 に変換

### OP-WRK-102 変更
#### 業務ルール
- 事前条件: 状態=入力中(確定済みは WRK-E110)
- 差異区分は再判定する(DT-WRK-101)

#### データ更新仕様
| テーブル | 操作 | 内容 |
|---|---|---|
| WORK_ACTUAL | UPDATE | 項目更新、差異区分を再設定 |
| WORK_ACTUAL_DETAIL | DELETE→INSERT | 全置換 |
| WORK_SCHEDULE | SELECT | 差異判定用 |

#### 事後条件・排他
- 楽観排他: WORK_ACTUAL.ROW_VERSION(不一致は WRK-E111)

### OP-WRK-103 確定
#### 業務ルール
- 事前条件: 状態=入力中、明細1件以上(WRK-E112)
- 差異区分が「予定外」「超過」の場合は理由の入力が必須(WRK-E113)

#### データ更新仕様
| テーブル | 操作 | 内容 |
|---|---|---|
| WORK_ACTUAL | UPDATE | 状態=確定、確定日時・確定者を設定 |

#### 事後条件・排他
- 楽観排他: WORK_ACTUAL.ROW_VERSION

### OP-WRK-110 詳細取得(予定との対比)
#### 取得内容
| テーブル | 取得内容 |
|---|---|
| WORK_ACTUAL | 全項目 |
| WORK_ACTUAL_DETAIL | 全項目 |
| WORK_SCHEDULE / DETAIL | 同一従業員・勤務日の確定済み予定の時間帯 |
| EMPLOYEE | 氏名 |

#### 事後条件・排他
- 予定がない場合は予定欄を空で返す。読み取り専用

<!-- related:begin -->
<!-- 自動生成: このブロックは frontmatter の related から tools/doclinks/related.py が生成する。手編集禁止（直すときは frontmatter を編集し python3 tools/doclinks/related.py --write） -->
## 関連文書

*この一覧は、このファイル先頭の frontmatter（`related`）から `tools/doclinks/related.py` が自動生成しています。*

- [設計書サンプル(塊→操作→画面)](../../index.md) — ID 規約・マーカー書式・未確定事項の一覧
- [AGG-WRK-001 勤務予定](AGG-WRK-001_勤務予定.md) — 業務ルール・更新仕様の正
- [Web API 処理方式](../../../architecture/webapi.md) — Minimal API の実装規則
<!-- related:end -->
