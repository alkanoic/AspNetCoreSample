<template>
  <div class="space-y-4 p-4">
    <h1 class="text-xl font-bold">勤務予定の登録</h1>
    <ApiErrors :errors="errors.length > 0 ? errors : permissionErrors" />
    <form class="space-y-4" @submit.prevent="submit">
      <EmployeeSelect
        v-model="employeeId"
        :loaded="loaded"
        :own="ownEmployee"
        :searchable="can(EmployeePolicies.Manage)"
        :error="employeeError"
      />
      <UFormField label="勤務日" name="workDate" required>
        <UInput v-model="workDate" type="date" required />
      </UFormField>
      <fieldset>
        <legend class="mb-1 text-sm font-medium">明細(開始・終了)</legend>
        <WorkScheduleDetailsEditor v-model="details" />
      </fieldset>
      <div class="flex gap-2">
        <UButton type="submit" :disabled="!canRegister || submitting"
          >登録</UButton
        >
        <UButton to="/work-schedules" color="neutral" variant="outline">
          戻る
        </UButton>
      </div>
    </form>
  </div>
</template>

<script setup lang="ts">
  import type {
    WorkScheduleDetailInput,
    WorkScheduleError,
  } from "~/composables/useWorkScheduleApi";
  import { EmployeePolicies } from "~/constants/generated/Employee";
  import { WorkSchedulePolicies } from "~/constants/generated/WorkSchedule";

  // SCR-WRK-010 勤務予定の登録画面(新規モード)
  definePageMeta({ middleware: "auth" });

  const api = useWorkScheduleApi();
  const {
    can,
    hasTarget,
    loaded,
    ownEmployee,
    fillOwnEmployeeId,
    permissionErrors,
  } = usePermissions();
  // 登録できる役割があり、登録できる従業員がいる
  const canRegister = computed(
    () =>
      can(WorkSchedulePolicies.Register) &&
      hasTarget(WorkSchedulePolicies.AllEmployees)
  );
  const employeeId = ref("");
  fillOwnEmployeeId(employeeId);
  const employeeError = ref("");
  watch(employeeId, () => (employeeError.value = ""));
  const workDate = ref("");
  const details = ref<WorkScheduleDetailInput[]>([]);
  const errors = ref<WorkScheduleError[]>([]);
  const submitting = ref(false);

  // 登録ボタン(OP-WRK-001)。明細 0 件でも押下できる。業務ルールの判定は WebApi が行う
  async function submit() {
    errors.value = [];
    // 従業員を選んでいなければ、登録せずにその欄を示す
    if (employeeId.value === "") {
      employeeError.value = "従業員を選択してください";
      return;
    }
    submitting.value = true;
    try {
      const result = await api.register({
        employeeId: Number(employeeId.value),
        workDate: workDate.value,
        details: details.value,
      });
      if (result.ok) {
        // 成功時は詳細モードへ遷移する
        await navigateTo(`/work-schedules/${result.data.id}`);
      } else {
        errors.value = result.errors;
      }
    } finally {
      submitting.value = false;
    }
  }
</script>
