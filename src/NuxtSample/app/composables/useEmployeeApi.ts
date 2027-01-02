import {
  employeesChange,
  employeesGet,
  employeesLinkUser,
  employeesList,
  employeesRegister,
  employeesUnlinkUser,
} from "~/api/generated/endpoints";
import type {
  ChangeEmployeeRequest,
  EmployeesListParams,
  EmployeeVersionRequest,
  LinkEmployeeUserRequest,
  RegisterEmployeeRequest,
} from "~/api/generated/model";
import { toResult } from "~/api/apiResult";

/**
 * 従業員 API の呼び出し。画面は SCR-EMP-010 と SCR-EMP-011。勤務の画面で従業員を選ぶときにも使う。
 * 通信の関数と型は、swagger.json から生成したもの(app/api/generated)を使う
 */

export type {
  EmployeeDetailView,
  EmployeeListResult as EmployeeList,
} from "~/api/generated/model";

/** 一覧の検索条件(入力欄の値)。空の項目は条件にしない */
export interface EmployeeSearchCondition {
  keyword: string;
  includeRetired: boolean;
}

/** 従業員の選択肢 */
export interface EmployeeOption {
  id: number;
  label: string;
}

/** 従業員の選択肢の表示名。同姓同名の人を見分けられるように、番号を付ける */
export function employeeLabel(employee: {
  employeeNumber: string;
  employeeName: string;
  retirementDate?: string | null;
}): string {
  const label = `${employee.employeeNumber} ${employee.employeeName}`;
  return employee.retirementDate
    ? `${label}(退職日 ${employee.retirementDate})`
    : label;
}

export function useEmployeeApi() {
  return {
    /** OP-EMP-001 登録 */
    register: (body: RegisterEmployeeRequest) =>
      toResult(employeesRegister(body)),
    /** OP-EMP-002 変更 */
    change: (id: number, body: ChangeEmployeeRequest) =>
      toResult(employeesChange(id, body)),
    /** OP-EMP-003 ユーザーの結び付け */
    linkUser: (id: number, body: LinkEmployeeUserRequest) =>
      toResult(employeesLinkUser(id, body)),
    /** OP-EMP-004 結び付けの解除 */
    unlinkUser: (id: number, body: EmployeeVersionRequest) =>
      toResult(employeesUnlinkUser(id, body)),
    /** OP-EMP-010 詳細取得 */
    get: (id: number) => toResult(employeesGet(id)),
    /** OP-EMP-011 一覧取得 */
    list: (
      condition: EmployeeSearchCondition,
      page: number,
      pageSize: number
    ) => {
      const params: EmployeesListParams = {
        Page: page,
        PageSize: pageSize,
        IncludeRetired: condition.includeRetired,
      };
      if (condition.keyword) params.Keyword = condition.keyword;
      return toResult(employeesList(params));
    },
  };
}
