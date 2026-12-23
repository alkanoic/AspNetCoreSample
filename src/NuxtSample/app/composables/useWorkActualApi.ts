import {
  workActualsChange,
  workActualsConfirm,
  workActualsGet,
  workActualsRegister,
} from "~/api/generated/endpoints";
import type {
  ChangeWorkActualRequest,
  ConfirmWorkActualRequest,
  RegisterWorkActualRequest,
} from "~/api/generated/model";
import { toResult, type ApiErrorItem } from "~/api/apiResult";
import {
  WorkActualDifferenceTypeLabels,
  WorkActualStatusLabels,
} from "~/constants/generated/WorkActual";

/**
 * 勤務実績 API の呼び出し。画面は SCR-WRK-110。
 * 通信の関数と型は、swagger.json から生成したもの(app/api/generated)を使う
 */

export type {
  WorkActualDetailInput,
  WorkActualDetailView,
} from "~/api/generated/model";

export type WorkActualError = ApiErrorItem;

/** 状態の表示名。設計書にない値は、そのまま表示する */
export function actualStatusLabel(status: string): string {
  const labels: Record<string, string> = WorkActualStatusLabels;
  return labels[status] ?? status;
}

/** 差異区分の表示名。設計書にない値は、そのまま表示する */
export function differenceTypeLabel(differenceType: string): string {
  const labels: Record<string, string> = WorkActualDifferenceTypeLabels;
  return labels[differenceType] ?? differenceType;
}

export function useWorkActualApi() {
  return {
    /** OP-WRK-101 登録 */
    register: (body: RegisterWorkActualRequest) =>
      toResult(workActualsRegister(body)),
    /** OP-WRK-102 変更 */
    change: (id: number, body: ChangeWorkActualRequest) =>
      toResult(workActualsChange(id, body)),
    /** OP-WRK-103 確定 */
    confirm: (id: number, body: ConfirmWorkActualRequest) =>
      toResult(workActualsConfirm(id, body)),
    /** OP-WRK-110 詳細取得(予定との対比) */
    get: (id: number) => toResult(workActualsGet(id)),
  };
}
