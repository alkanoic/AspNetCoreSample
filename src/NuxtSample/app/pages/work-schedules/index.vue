<template>
  <div class="p-4">
    <h1 class="text-xl font-bold">勤務予定の一覧</h1>
    <WorkScheduleErrors :errors="errors" />
    <NuxtLink to="/work-schedules/new" class="btn btn-primary">
      新規登録
    </NuxtLink>
    <form class="mt-4 flex flex-wrap items-end gap-2" @submit.prevent="search">
      <div class="form-control">
        <label class="label" for="from">勤務日(から)</label>
        <input
          id="from"
          v-model="input.from"
          type="date"
          class="input input-bordered"
        />
      </div>
      <div class="form-control">
        <label class="label" for="to">勤務日(まで)</label>
        <input
          id="to"
          v-model="input.to"
          type="date"
          class="input input-bordered"
        />
      </div>
      <div class="form-control">
        <label class="label" for="employeeId">従業員ID</label>
        <input
          id="employeeId"
          v-model="input.employeeId"
          type="number"
          min="1"
          class="input input-bordered"
        />
      </div>
      <div class="form-control">
        <label class="label" for="status">状態</label>
        <select
          id="status"
          v-model="input.status"
          class="select select-bordered"
        >
          <option value="">すべて</option>
          <option
            v-for="status in Object.values(WorkScheduleStatus)"
            :key="status"
            :value="status"
          >
            {{ statusLabel(status) }}
          </option>
        </select>
      </div>
      <button class="btn btn-primary" :disabled="loading">検索</button>
    </form>
    <template v-if="result">
      <p class="mt-4" data-testid="total-count">{{ result.totalCount }}件</p>
      <p v-if="result.totalCount === 0">該当する勤務予定はありません</p>
      <template v-else>
        <table class="table w-full">
          <thead>
            <tr>
              <th>勤務日</th>
              <th>従業員</th>
              <th>状態</th>
              <th>明細件数</th>
            </tr>
          </thead>
          <tbody>
            <tr
              v-for="item in result.items"
              :key="item.id"
              data-testid="schedule-row"
            >
              <td>
                <NuxtLink :to="`/work-schedules/${item.id}`" class="link">
                  {{ item.workDate }}
                </NuxtLink>
              </td>
              <td>{{ item.employeeName }}</td>
              <td>{{ statusLabel(item.status) }}</td>
              <td>{{ item.detailCount }}</td>
            </tr>
          </tbody>
        </table>
        <div class="mt-4 flex items-center gap-2">
          <button
            type="button"
            class="btn btn-sm"
            :disabled="page <= 1 || loading"
            @click="load(page - 1)"
          >
            前へ
          </button>
          <span data-testid="page">{{ page }} / {{ pageCount }}</span>
          <button
            type="button"
            class="btn btn-sm"
            :disabled="page >= pageCount || loading"
            @click="load(page + 1)"
          >
            次へ
          </button>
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
  import { WorkScheduleStatus } from "~/constants/generated/WorkSchedule";

  // SCR-WRK-011 勤務予定の一覧画面
  definePageMeta({ middleware: "auth" });

  const PAGE_SIZE = 20;

  const api = useWorkScheduleApi();
  const input = reactive<WorkScheduleSearchCondition>({
    from: "",
    to: "",
    employeeId: "",
    status: "",
  });
  // 最後に検索した条件。ページ送りでは入力中の値ではなく、こちらを使う
  let applied: WorkScheduleSearchCondition = { ...input };
  const page = ref(1);
  const result = ref<WorkScheduleList>();
  const errors = ref<WorkScheduleError[]>([]);
  const loading = ref(false);

  const pageCount = computed(() =>
    Math.ceil((result.value?.totalCount ?? 0) / PAGE_SIZE)
  );

  onMounted(() => load(1));

  // 検索ボタン: 入力した条件で 1 ページ目から表示する
  function search() {
    applied = { ...input };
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
