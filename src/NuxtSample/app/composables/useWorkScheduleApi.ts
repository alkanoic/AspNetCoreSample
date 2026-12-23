import {
  workSchedulesChange,
  workSchedulesConfirm,
  workSchedulesGet,
  workSchedulesList,
  workSchedulesRegister,
} from "~/api/generated/endpoints";
import type {
  ChangeWorkScheduleRequest,
  RegisterWorkScheduleRequest,
  WorkScheduleErrorItem,
  WorkSchedulesListParams,
  WorkScheduleVersionRequest,
} from "~/api/generated/model";
import { WebApiError } from "~/api/webApiFetch";

/**
 * 勤務予定 API の呼び出し。画面は SCR-WRK-010 と SCR-WRK-011。
 * 通信の関数と型は、swagger.json から生成したもの(app/api/generated)を使う
 */

export type {
  WorkScheduleDetailInput,
  WorkScheduleDetailView,
  WorkScheduleListResult as WorkScheduleList,
} from "~/api/generated/model";

/** WebApi の業務エラー。文言は WebApi の応答をそのまま表示する */
export type WorkScheduleError = WorkScheduleErrorItem;

/** 一覧画面の検索条件(入力欄の値)。空の項目は条件にしない */
export interface WorkScheduleSearchCondition {
  from: string;
  to: string;
  employeeId: string | number;
  status: string;
}

export type WorkScheduleResult<T> =
  | { ok: true; data: T }
  | { ok: false; status: number; errors: WorkScheduleError[] };

/** 状態の DB 保存値(WorkScheduleStatus)と表示名 */
export const WORK_SCHEDULE_STATUS = {
  draft: "Draft",
  confirmed: "Confirmed",
} as const;

export function statusLabel(status: string): string {
  if (status === WORK_SCHEDULE_STATUS.draft) return "下書き";
  if (status === WORK_SCHEDULE_STATUS.confirmed) return "確定";
  return status;
}

/** 排他エラー(OP-WRK-002 / 003 の WRK-E011) */
export const CONCURRENCY_CONFLICT = "WRK-E011";

/** 時刻を入力欄用の HH:mm にそろえる */
export function toInputTime(time: string): string {
  return time.slice(0, 5);
}

/** 失敗を例外ではなく値で返す */
async function toResult<T>(call: Promise<T>): Promise<WorkScheduleResult<T>> {
  try {
    return { ok: true, data: await call };
  } catch (error) {
    if (error instanceof WebApiError) {
      return { ok: false, status: error.status, errors: error.errors };
    }
    throw error;
  }
}

export function useWorkScheduleApi() {
  return {
    /** OP-WRK-001 登録 */
    register: (body: RegisterWorkScheduleRequest) =>
      toResult(workSchedulesRegister(body)),
    /** OP-WRK-002 変更 */
    change: (id: number, body: ChangeWorkScheduleRequest) =>
      toResult(workSchedulesChange(id, body)),
    /** OP-WRK-003 確定 */
    confirm: (id: number, body: WorkScheduleVersionRequest) =>
      toResult(workSchedulesConfirm(id, body)),
    /** OP-WRK-010 詳細取得 */
    get: (id: number) => toResult(workSchedulesGet(id)),
    /** OP-WRK-011 一覧取得 */
    list: (
      condition: WorkScheduleSearchCondition,
      page: number,
      pageSize: number
    ) => {
      const params: WorkSchedulesListParams = {
        Page: page,
        PageSize: pageSize,
      };
      if (condition.from) params.From = condition.from;
      if (condition.to) params.To = condition.to;
      if (condition.employeeId !== "") {
        params.EmployeeId = Number(condition.employeeId);
      }
      if (condition.status) params.Status = condition.status;
      return toResult(workSchedulesList(params));
    },
  };
}
