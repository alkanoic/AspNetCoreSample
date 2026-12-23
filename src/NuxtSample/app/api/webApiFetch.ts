import { useAuthStore } from "~/store/authStore";
import type { WorkScheduleErrorItem } from "./generated/model";

/** WebApi の呼び出しの失敗。errors は、そのまま画面に表示できる */
export class WebApiError extends Error {
  constructor(
    readonly status: number,
    readonly errors: WorkScheduleErrorItem[]
  ) {
    super(errors.map((error) => `[${error.code}] ${error.message}`).join("\n"));
    this.name = "WebApiError";
  }
}

const fail = (status: number, code: string, message: string) =>
  new WebApiError(status, [{ code, message, field: null }]);

/**
 * 生成した API クライアント(generated/)が使う通信処理。
 * 接続先とアクセストークンを付け、失敗は WebApiError にする
 */
export async function webApiFetch<T>(
  path: string,
  options: RequestInit
): Promise<T> {
  const headers = new Headers(options.headers);
  headers.set("accept", "application/json");
  headers.set("Authorization", `Bearer ${useAuthStore().getAccessToken}`);

  let response: Response;
  try {
    response = await fetch(`${useRuntimeConfig().public.apiBaseUrl}${path}`, {
      ...options,
      headers,
    });
  } catch (error) {
    console.error(error);
    throw fail(0, "NETWORK", "サーバーに接続できません");
  }

  if (response.ok) {
    return (response.status === 204 ? undefined : await response.json()) as T;
  }
  if (response.status === 401) {
    throw fail(401, "UNAUTHORIZED", "ログインが必要です");
  }
  if (response.status === 403) {
    throw fail(403, "FORBIDDEN", "この操作を行う権限がありません");
  }
  // 本文が業務エラーの形でない場合は、汎用のエラーにする
  const body = (await response.json().catch(() => null)) as {
    errors?: WorkScheduleErrorItem[];
  } | null;
  throw Array.isArray(body?.errors) && body.errors.length > 0
    ? new WebApiError(response.status, body.errors)
    : fail(
        response.status,
        "ERROR",
        `エラーが発生しました(${response.status})`
      );
}
