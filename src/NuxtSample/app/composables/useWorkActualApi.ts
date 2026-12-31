import {
  workActualsChange,
  workActualsConfirm,
  workActualsGet,
  workActualsList,
  workActualsRegister,
  workActualsUnconfirm,
} from "~/api/generated/endpoints";
import type {
  ChangeWorkActualRequest,
  ConfirmWorkActualRequest,
  RegisterWorkActualRequest,
  UnconfirmWorkActualRequest,
  WorkActualsListParams,
} from "~/api/generated/model";
import { toResult, type ApiErrorItem } from "~/api/apiResult";
import {
  WorkActualDifferenceTypeLabels,
  WorkActualStatusLabels,
} from "~/constants/generated/WorkActual";

/**
 * 勤務実績 API の呼び出し。画面は SCR-WRK-110 と SCR-WRK-111。
 * 通信の関数と型は、swagger.json から生成したもの(app/api/generated)を使う
 */

export type {
  WorkActualDetailInput,
  WorkActualDetailView,
  WorkActualListResult as WorkActualList,
} from "~/api/generated/model";

export type WorkActualError = ApiErrorItem;

/** 一覧画面の検索条件(入力欄の値)。空の項目は条件にしない */
export interface WorkActualSearchCondition {
  from: string;
  to: string;
  employeeId: string | number;
  status: string;
  differenceType: string;
}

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
    /** OP-WRK-104 確定解除 */
    unconfirm: (id: number, body: UnconfirmWorkActualRequest) =>
      toResult(workActualsUnconfirm(id, body)),
    /** OP-WRK-110 詳細取得(予定との対比) */
    get: (id: number) => toResult(workActualsGet(id)),
    /** OP-WRK-111 一覧取得 */
    list: (
      condition: WorkActualSearchCondition,
      page: number,
      pageSize: number
    ) => {
      const params: WorkActualsListParams = { Page: page, PageSize: pageSize };
      if (condition.from) params.From = condition.from;
      if (condition.to) params.To = condition.to;
      if (condition.employeeId !== "") {
        params.EmployeeId = Number(condition.employeeId);
      }
      if (condition.status) params.Status = condition.status;
      if (condition.differenceType) {
        params.DifferenceType = condition.differenceType;
      }
      return toResult(workActualsList(params));
    },
  };
}
