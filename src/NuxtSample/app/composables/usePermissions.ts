import { mePermissions } from "~/api/generated/endpoints";
import type { MyPermissions } from "~/api/generated/model";
import { toResult, type ApiErrorItem } from "~/api/apiResult";
import {
  employeeLabel,
  type EmployeeOption,
} from "~/composables/useEmployeeApi";

/**
 * ログインユーザーの権限。押せないボタンを非活性にするために使う。
 * 操作してよいかの判定は WebApi が行う。取得できるまでと、取得に失敗したときは、権限がないものとして扱う
 */
export function usePermissions() {
  const permissions = ref<MyPermissions>();
  const permissionErrors = ref<ApiErrorItem[]>([]);

  onMounted(async () => {
    const result = await toResult(mePermissions());
    if (result.ok) {
      permissions.value = result.data;
    } else {
      permissionErrors.value = result.errors;
    }
  });

  /** ポリシー(~/constants/generated の <塊>Policies)を満たすか */
  const can = (policy: string): boolean =>
    permissions.value?.policies.includes(policy) ?? false;

  /** 操作できる従業員がいるか。全従業員を対象にできるか、本人がいれば true */
  const hasTarget = (allEmployeesPolicy: string): boolean =>
    can(allEmployeesPolicy) || permissions.value?.employeeId != null;

  /** 権限を取得し終えたか */
  const loaded = computed(() => permissions.value !== undefined);

  /** 本人の従業員。いなければ undefined */
  const ownEmployee = computed<EmployeeOption | undefined>(() => {
    const own = permissions.value;
    return own?.employeeId == null
      ? undefined
      : {
          id: own.employeeId,
          label: employeeLabel({
            employeeNumber: own.employeeNumber ?? "",
            employeeName: own.employeeName ?? "",
          }),
        };
  });

  /** 従業員の選択に、本人を入れる。本人がいないか、選択済みなら何もしない */
  const fillOwnEmployeeId = (employeeId: Ref<string>): void => {
    watch(ownEmployee, (own) => {
      if (own && employeeId.value === "") {
        employeeId.value = String(own.id);
      }
    });
  };

  return {
    can,
    hasTarget,
    loaded,
    ownEmployee,
    fillOwnEmployeeId,
    permissionErrors,
  };
}
