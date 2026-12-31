import { mePermissions } from "~/api/generated/endpoints";
import type { MyPermissions } from "~/api/generated/model";
import { toResult, type ApiErrorItem } from "~/api/apiResult";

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

  return { can, hasTarget, permissionErrors };
}
