<template>
  <div class="space-y-4 p-4">
    <h1 class="text-xl font-bold">勤務予定の一覧</h1>
    <ApiErrors :errors="errors.length > 0 ? errors : permissionErrors" />
    <UButton to="/work-schedules/new" :disabled="!canRegister"
      >新規登録</UButton
    >
    <form class="flex flex-wrap items-end gap-2" @submit.prevent="search">
      <UFormField label="勤務日(から)" name="from">
        <UInput v-model="input.from" type="date" />
      </UFormField>
      <UFormField label="勤務日(まで)" name="to">
        <UInput v-model="input.to" type="date" />
      </UFormField>
      <EmployeeSelect
        v-model="input.employeeId"
        allow-all
        :loaded="loaded"
        :own="ownEmployee"
        :searchable="can(EmployeePolicies.Manage)"
      />
      <UFormField label="状態" name="status">
        <USelect v-model="input.status" :items="statusItems" class="w-32" />
      </UFormField>
      <UButton type="submit" :disabled="loading">検索</UButton>
    </form>
    <template v-if="result">
      <p data-testid="total-count">{{ result.totalCount }}件</p>
      <p v-if="result.totalCount === 0">該当する勤務予定はありません</p>
      <template v-else>
        <table class="w-full text-left">
          <thead class="text-muted text-sm">
            <tr>
              <th class="p-2 font-medium">勤務日</th>
              <th class="p-2 font-medium">従業員</th>
              <th class="p-2 font-medium">状態</th>
              <th class="p-2 font-medium">明細件数</th>
            </tr>
          </thead>
          <tbody class="divide-default border-default divide-y border-y">
            <tr
              v-for="item in result.items"
              :key="item.id"
              data-testid="schedule-row"
            >
              <td class="p-2">
                <NuxtLink
                  :to="`/work-schedules/${item.id}`"
                  class="text-primary underline"
                >
                  {{ item.workDate }}
                </NuxtLink>
              </td>
              <td class="p-2">{{ item.employeeName }}</td>
              <td class="p-2">{{ statusLabel(item.status) }}</td>
              <td class="p-2">{{ item.detailCount }}</td>
            </tr>
          </tbody>
        </table>
        <div class="flex items-center gap-2">
          <UButton
            color="neutral"
            variant="outline"
            size="sm"
            :disabled="page <= 1 || loading"
            @click="load(page - 1)"
          >
            前へ
          </UButton>
          <span data-testid="page">{{ page }} / {{ pageCount }}</span>
          <UButton
            color="neutral"
            variant="outline"
            size="sm"
            :disabled="page >= pageCount || loading"
            @click="load(page + 1)"
          >
            次へ
          </UButton>
        </div>
      </template>
    </template>
  </div>
</template>

<script setup lang="ts">
  import {
    statusLabel,
    type WorkScheduleError,
    type WorkScheduleList,
    type WorkScheduleSearchCondition,
  } from "~/composables/useWorkScheduleApi";
  import { EmployeePolicies } from "~/constants/generated/Employee";
  import {
    WorkSchedulePolicies,
    WorkScheduleStatus,
  } from "~/constants/generated/WorkSchedule";

  // SCR-WRK-011 勤務予定の一覧画面
  definePageMeta({ middleware: "auth" });

  const PAGE_SIZE = 20;
  // USelect は空文字の値を選択肢にできないため、「すべて」に専用の値を使う
  const ALL_STATUSES = "all";
  const statusItems = [
    { label: "すべて", value: ALL_STATUSES },
    ...Object.values(WorkScheduleStatus).map((status) => ({
      label: statusLabel(status),
      value: status as string,
    })),
  ];

  const api = useWorkScheduleApi();
  const { can, hasTarget, loaded, ownEmployee, permissionErrors } =
    usePermissions();
  // 登録できる役割があり、登録できる従業員がいる
  const canRegister = computed(
    () =>
      can(WorkSchedulePolicies.Register) &&
      hasTarget(WorkSchedulePolicies.AllEmployees)
  );
  const input = reactive<WorkScheduleSearchCondition>({
    from: "",
    to: "",
    employeeId: "",
    status: ALL_STATUSES,
  });
  // 最後に検索した条件。ページ送りでは入力中の値ではなく、こちらを使う
  let applied = toCondition();
  const page = ref(1);
  const result = ref<WorkScheduleList>();
  const errors = ref<WorkScheduleError[]>([]);
  const loading = ref(false);

  const pageCount = computed(() =>
    Math.ceil((result.value?.totalCount ?? 0) / PAGE_SIZE)
  );

  onMounted(() => load(1));

  function toCondition(): WorkScheduleSearchCondition {
    return {
      ...input,
      status: input.status === ALL_STATUSES ? "" : input.status,
    };
  }

  // 検索ボタン: 入力した条件で 1 ページ目から表示する
  function search() {
    applied = toCondition();
    return load(1);
  }

  // 一覧取得(OP-WRK-011)
  async function load(target: number) {
    errors.value = [];
    loading.value = true;
    try {
      const response = await api.list(applied, target, PAGE_SIZE);
      if (response.ok) {
        result.value = response.data;
        page.value = target;
      } else {
        result.value = undefined;
        errors.value = response.errors;
      }
    } finally {
      loading.value = false;
    }
  }
</script>
