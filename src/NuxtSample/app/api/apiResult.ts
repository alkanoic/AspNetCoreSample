import type { WorkScheduleErrorItem } from "./generated/model";
import { WebApiError } from "./webApiFetch";

/** WebApi の業務エラー。文言は WebApi の応答をそのまま表示する */
export type ApiErrorItem = WorkScheduleErrorItem;

export type ApiResult<T> =
  { ok: true; data: T } | { ok: false; status: number; errors: ApiErrorItem[] };

/** 失敗を例外ではなく値で返す */
export async function toResult<T>(call: Promise<T>): Promise<ApiResult<T>> {
  try {
    return { ok: true, data: await call };
  } catch (error) {
    if (error instanceof WebApiError) {
      return { ok: false, status: error.status, errors: error.errors };
    }
    throw error;
  }
}
