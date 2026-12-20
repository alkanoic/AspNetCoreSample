---
id: AGG-WRK-001
name: 勤務予定
root: WORK_SCHEDULE
code: Features/WorkSchedules
related:
  - path: ../../index.md
    note: "ID 規約・マーカー書式・未確定事項の一覧"
  - path: AGG-WRK-002_勤務実績.md
    note: "勤務予定を参照する勤務実績の塊"
  - path: ../../screens/SCR-WRK-010_勤務予定登録.md
    note: "操作の仕様を展開した画面設計"
  - path: ../../../architecture/webapi.md
    note: "Minimal API の実装規則"
---
# AGG-WRK-001 勤務予定

## 目的
従業員の日別の勤務予定(時間帯の明細を含む)を登録・変更・確定する単位。
勤務実績([AGG-WRK-002](AGG-WRK-002_勤務実績.md))は本塊を参照する。

## 構成一覧
| テーブル | 役割 | 多重度 | 備考 |
|---|---|---|---|
| WORK_SCHEDULE | ルート | 1 | 従業員×勤務日で一意 |
| WORK_SCHEDULE_DETAIL | 子(時間帯) | 0..n | 全置換で更新 |
| EMPLOYEE | 他塊参照 | 1 | 存在検証・氏名取得のみ |

## 状態遷移
```mermaid
stateDiagram-v2
    [*] --> 下書き: OP-WRK-001 登録
    下書き --> 下書き: OP-WRK-002 変更
    下書き --> 確定: OP-WRK-003 確定
    確定 --> 下書き: OP-WRK-004 確定解除
```
- 状態の DB 保存値は未確定(OPEN-WRK-001)。
- 確定状態では変更不可。確定後に実績が登録済みの場合、確定解除は不可(DT-WRK-003)。

## 未確定事項
| ID | 内容 | 影響する操作 | 状態 |
|---|---|---|---|
| OPEN-WRK-001 | 状態の DB 保存値。状態名は状態遷移図を正とし、状態マスタのテーブルは設けない。保存値は仮に Draft / Confirmed とする | OP-WRK-001〜004 | 未確定 |
| OPEN-WRK-002 | 予定登録権限の判定方式(権限の持ち方)。現状は認証済みであることのみを要求する | OP-WRK-001 | 未確定 |

## 操作

### OP-WRK-001 登録
#### 業務ルール
- 事前条件: ログインユーザーが対象従業員の予定登録権限を持つ(判定方式は未確定: OPEN-WRK-002)
- 判定: DT-WRK-001
- エラーコードとメッセージ

| コード | メッセージ |
|---|---|
| WRK-E001 | 開始時刻は終了時刻より前にしてください |
| WRK-E002 | 同一従業員・勤務日の予定が既に存在します |
| WRK-E003 | 明細の時間帯が重複しています |
| WRK-E004 | 従業員が存在しません |

**DT-WRK-001 登録可否**

| 開始<終了 | 従業員存在 | 同一日の予定あり | 明細重複 | 結果 | エラーコード |
|---|---|---|---|---|---|
| N | - | - | - | 不可 | WRK-E001 |
| Y | N | - | - | 不可 | WRK-E004 |
| Y | Y | Y | - | 不可 | WRK-E002 |
| Y | Y | N | Y | 不可 | WRK-E003 |
| Y | Y | N | N | 可 | - |

#### データ更新仕様
| テーブル | 操作 | 内容 |
|---|---|---|
| WORK_SCHEDULE | INSERT | 採番、状態=下書き、作成者・作成日時を設定 |
| WORK_SCHEDULE_DETAIL | INSERT | 入力明細を全件 |
| EMPLOYEE | SELECT | 存在検証のみ |

#### 事後条件・排他
- 事後条件: 状態=下書きの予定が1件増える
- 排他: 新規のため不要(一意制約違反は WRK-E002 に変換)

### OP-WRK-002 変更
#### 業務ルール
- 事前条件: 状態=下書き(確定済みは変更不可 → WRK-E010)
- 判定: 従業員・勤務日は変更不可のため、DT-WRK-001 のうち明細に関する条件(WRK-E001, WRK-E003)のみ評価する。WRK-E004, WRK-E002 は評価しない
- 追加エラーコードとメッセージ

| コード | メッセージ |
|---|---|
| WRK-E010 | 確定済みの予定は変更できません |
| WRK-E011 | 他のユーザーにより更新されています |

#### データ更新仕様
| テーブル | 操作 | 内容 |
|---|---|---|
| WORK_SCHEDULE | UPDATE | ROW_VERSION を加算し、更新者・更新日時を設定(従業員・勤務日は変更不可) |
| WORK_SCHEDULE_DETAIL | DELETE→INSERT | 全置換 |

#### 事後条件・排他
- 楽観排他: WORK_SCHEDULE.ROW_VERSION 不一致で WRK-E011

### OP-WRK-003 確定
#### 業務ルール
- 判定: DT-WRK-002

**DT-WRK-002 確定可否**

| 状態 | 明細件数>=1 | 結果 | エラーコード |
|---|---|---|---|
| 下書き | Y | 可 | - |
| 下書き | N | 不可 | WRK-E012(確定には明細が1件以上必要) |
| 確定 | - | 不可 | WRK-E013(既に確定済み) |

#### データ更新仕様
| テーブル | 操作 | 内容 |
|---|---|---|
| WORK_SCHEDULE | UPDATE | 状態=確定、確定日時・確定者を設定 |
| WORK_SCHEDULE_DETAIL | SELECT | 件数確認のみ |

#### 事後条件・排他
- 楽観排他: WORK_SCHEDULE.ROW_VERSION

### OP-WRK-004 確定解除
#### 業務ルール
- 判定: DT-WRK-003

**DT-WRK-003 確定解除可否**

| 状態 | 勤務実績が存在 | 結果 | エラーコード |
|---|---|---|---|
| 確定 | N | 可 | - |
| 確定 | Y | 不可 | WRK-E014(実績登録済みのため解除できません) |
| 下書き | - | 不可 | WRK-E015(確定状態ではありません) |

#### データ更新仕様
| テーブル | 操作 | 内容 |
|---|---|---|
| WORK_SCHEDULE | UPDATE | 状態=下書き、確定日時・確定者をクリア |
| WORK_ACTUAL | SELECT | 存在確認のみ(他塊参照) |

#### 事後条件・排他
- 楽観排他: WORK_SCHEDULE.ROW_VERSION

### OP-WRK-010 詳細取得
#### 取得内容
| テーブル | 取得内容 |
|---|---|
| WORK_SCHEDULE | 全項目 |
| WORK_SCHEDULE_DETAIL | 全項目(開始時刻順) |
| EMPLOYEE | 氏名 |

#### 事後条件・排他
- 対象なしの場合は NotFound。読み取り専用(AsNoTracking+射影)

### OP-WRK-011 一覧取得
#### 取得内容
| テーブル | 取得内容 |
|---|---|
| WORK_SCHEDULE | 勤務日、状態 |
| WORK_SCHEDULE_DETAIL | 件数のみ |
| EMPLOYEE | 氏名 |

#### 事後条件・排他
- 検索条件: 期間、従業員、状態。勤務日降順、ページング

<!-- related:begin -->
<!-- 自動生成: このブロックは frontmatter の related から tools/doclinks/related.py が生成する。手編集禁止（直すときは frontmatter を編集し python3 tools/doclinks/related.py --write） -->
## 関連文書

*この一覧は、このファイル先頭の frontmatter（`related`）から `tools/doclinks/related.py` が自動生成しています。*

- [設計書サンプル(塊→操作→画面)](../../index.md) — ID 規約・マーカー書式・未確定事項の一覧
- [AGG-WRK-002 勤務実績](AGG-WRK-002_勤務実績.md) — 勤務予定を参照する勤務実績の塊
- [SCR-WRK-010 勤務予定の登録画面](../../screens/SCR-WRK-010_勤務予定登録.md) — 操作の仕様を展開した画面設計
- [Web API 処理方式](../../../architecture/webapi.md) — Minimal API の実装規則
<!-- related:end -->
