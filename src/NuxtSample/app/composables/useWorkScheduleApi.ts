import { useAuthStore } from "~/store/authStore";

/** 勤務予定 API(WebApi の /api/work-schedules)の呼び出し。画面は SCR-WRK-010 と SCR-WRK-011。 */

/** 明細の時間帯。時刻は HH:mm または HH:mm:ss */
export interface WorkScheduleDetailInput {
  startTime: string;
  endTime: string;
}

/** OP-WRK-010 詳細取得の応答 */
export interface WorkScheduleDetailView {
  id: number;
  employeeId: number;
  employeeName: string;
  workDate: string;
  status: string;
  confirmedAt: string | null;
  confirmedBy: string | null;
  rowVersion: number;
  details: (WorkScheduleDetailInput & { id: number })[];
}

/** OP-WRK-011 一覧取得の検索条件。空の項目は条件にしない */
export interface WorkScheduleSearchCondition {
  from: string;
  to: string;
  employeeId: string | number;
  status: string;
}

/** OP-WRK-011 一覧取得の応答 */
export interface WorkScheduleList {
  totalCount: number;
  items: {
    id: number;
    workDate: string;
    status: string;
    employeeId: number;
    employeeName: string;
    detailCount: number;
  }[];
}

/** WebApi の業務エラー(WorkScheduleErrorItem)。文言は WebApi の応答をそのまま表示する */
export interface WorkScheduleError {
  code: string;
  message: string;
  field: string | null;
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

function fail(status: number, code: string, message: string) {
  return {
    ok: false,
    status,
    errors: [{ code, message, field: null }],
  } as const;
}

export function useWorkScheduleApi() {
  const authStore = useAuthStore();
  const baseUrl = `${useRuntimeConfig().public.apiBaseUrl}/api/work-schedules`;

  async function request<T>(
    method: string,
    path: string,
    body?: unknown
  ): Promise<WorkScheduleResult<T>> {
    let response: Response;
    try {
      response = await fetch(`${baseUrl}${path}`, {
        method,
        headers: {
          accept: "application/json",
          Authorization: `Bearer ${authStore.getAccessToken}`,
          ...(body === undefined ? {} : { "Content-Type": "application/json" }),
        },
        ...(body === undefined ? {} : { body: JSON.stringify(body) }),
      });
    } catch (error) {
      console.error(error);
      return fail(0, "NETWORK", "サーバーに接続できません");
    }

    if (response.ok) {
      const data = response.status === 204 ? undefined : await response.json();
      return { ok: true, data: data as T };
    }
    if (response.status === 401) {
      return fail(401, "UNAUTHORIZED", "ログインが必要です");
    }
    if (response.status === 403) {
      return fail(403, "FORBIDDEN", "この操作を行う権限がありません");
    }
    try {
      const data = (await response.json()) as { errors?: WorkScheduleError[] };
      if (data.errors?.length) {
        return { ok: false, status: response.status, errors: data.errors };
      }
    } catch {
      // 本文が JSON でない場合は下の汎用エラーにする
    }
    return fail(
      response.status,
      "ERROR",
      `エラーが発生しました(${response.status})`
    );
  }

  return {
    /** OP-WRK-001 登録 */
    register: (
      employeeId: number,
      workDate: string,
      details: WorkScheduleDetailInput[]
    ) =>
      request<{ id: number }>("POST", "/", { employeeId, workDate, details }),
    /** OP-WRK-002 変更 */
    change: (
      id: number,
      rowVersion: number,
      details: WorkScheduleDetailInput[]
    ) => request<undefined>("PUT", `/${id}`, { rowVersion, details }),
    /** OP-WRK-003 確定 */
    confirm: (id: number, rowVersion: number) =>
      request<undefined>("POST", `/${id}/confirm`, { rowVersion }),
    /** OP-WRK-010 詳細取得 */
    get: (id: number) => request<WorkScheduleDetailView>("GET", `/${id}`),
    /** OP-WRK-011 一覧取得 */
    list: (
      condition: WorkScheduleSearchCondition,
      page: number,
      pageSize: number
    ) => {
      const query = new URLSearchParams({
        page: String(page),
        pageSize: String(pageSize),
      });
      for (const [key, value] of Object.entries(condition)) {
        if (value !== "") query.set(key, String(value));
      }
      return request<WorkScheduleList>("GET", `?${query}`);
    },
  };
}
