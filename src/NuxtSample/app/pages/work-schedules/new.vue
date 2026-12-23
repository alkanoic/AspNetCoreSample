<template>
  <div class="p-4">
    <h1 class="text-xl font-bold">勤務予定の登録</h1>
    <WorkScheduleErrors :errors="errors" />
    <form @submit.prevent="submit">
      <div class="form-control">
        <label class="label" for="employeeId">従業員ID</label>
        <input
          id="employeeId"
          v-model="employeeId"
          type="number"
          min="1"
          class="input input-bordered"
          required
        />
      </div>
      <div class="form-control">
        <label class="label" for="workDate">勤務日</label>
        <input
          id="workDate"
          v-model="workDate"
          type="date"
          class="input input-bordered"
          required
        />
      </div>
      <div class="form-control">
        <span class="label">明細(開始・終了)</span>
        <WorkScheduleDetailsEditor v-model="details" />
      </div>
      <div class="mt-4 flex gap-2">
        <button class="btn btn-primary" :disabled="submitting">登録</button>
        <NuxtLink to="/work-schedules" class="btn">戻る</NuxtLink>
      </div>
    </form>
  </div>
</template>

<script setup lang="ts">
  import type {
    WorkScheduleDetailInput,
    WorkScheduleError,
  } from "~/composables/useWorkScheduleApi";

  // SCR-WRK-010 勤務予定の登録画面(新規モード)
  definePageMeta({ middleware: "auth" });

  const api = useWorkScheduleApi();
  const employeeId = ref("");
  const workDate = ref("");
  const details = ref<WorkScheduleDetailInput[]>([]);
  const errors = ref<WorkScheduleError[]>([]);
  const submitting = ref(false);

  // 登録ボタン(OP-WRK-001)。明細 0 件でも押下できる。業務ルールの判定は WebApi が行う
  async function submit() {
    errors.value = [];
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
