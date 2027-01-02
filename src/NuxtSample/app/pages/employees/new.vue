<template>
  <div class="space-y-4 p-4">
    <h1 class="text-xl font-bold">従業員の登録</h1>
    <ApiErrors :errors="errors.length > 0 ? errors : permissionErrors" />
    <form class="space-y-4" @submit.prevent="submit">
      <UFormField label="従業員番号" name="employeeNumber" required>
        <UInput v-model="employeeNumber" required />
      </UFormField>
      <UFormField label="氏名" name="employeeName" required>
        <UInput v-model="employeeName" required />
      </UFormField>
      <div class="flex gap-2">
        <UButton
          type="submit"
          :disabled="!can(EmployeePolicies.Manage) || submitting"
          >登録</UButton
        >
        <UButton to="/employees" color="neutral" variant="outline">
          戻る
        </UButton>
      </div>
    </form>
  </div>
</template>

<script setup lang="ts">
  import type { ApiErrorItem } from "~/api/apiResult";
  import { EmployeePolicies } from "~/constants/generated/Employee";

  // SCR-EMP-010 従業員の登録画面(新規モード)
  definePageMeta({ middleware: "auth" });

  const api = useEmployeeApi();
  const { can, permissionErrors } = usePermissions();
  const employeeNumber = ref("");
  const employeeName = ref("");
  const errors = ref<ApiErrorItem[]>([]);
  const submitting = ref(false);

  // 登録ボタン(OP-EMP-001)。業務ルールの判定は WebApi が行う
  async function submit() {
    errors.value = [];
    submitting.value = true;
    try {
      const result = await api.register({
        employeeNumber: employeeNumber.value,
        employeeName: employeeName.value,
      });
      if (result.ok) {
        // 成功時は詳細モードへ遷移する
        await navigateTo(`/employees/${result.data.id}`);
      } else {
        errors.value = result.errors;
      }
    } finally {
      submitting.value = false;
    }
  }
</script>
