<template>
  <div class="space-y-4 p-4">
    <h1 class="text-xl font-bold">勤務実績の一覧</h1>
    <ApiErrors :errors="errors.length > 0 ? errors : permissionErrors" />
    <UButton to="/work-actuals/new" :disabled="!canRegister">新規登録</UButton>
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
      <UFormField label="差異区分" name="differenceType">
        <USelect
          v-model="input.differenceType"
          :items="differenceTypeItems"
          class="w-32"
        />
      </UFormField>
      <UButton type="submit" :disabled="loading">検索</UButton>
    </form>
    <template v-if="result">
      <p data-testid="total-count">{{ result.totalCount }}件</p>
      <p v-if="result.totalCount === 0">該当する勤務実績はありません</p>
      <template v-else>
        <table class="w-full text-left">
          <thead class="text-muted text-sm">
            <tr>
              <th class="p-2 font-medium">勤務日</th>
              <th class="p-2 font-medium">従業員</th>
              <th class="p-2 font-medium">状態</th>
              <th class="p-2 font-medium">差異区分</th>
              <th class="p-2 font-medium">明細件数</th>
            </tr>
          </thead>
          <tbody class="divide-default border-default divide-y border-y">
            <tr
              v-for="item in result.items"
              :key="item.id"
              data-testid="actual-row"
            >
              <td class="p-2">
                <NuxtLink
                  :to="`/work-actuals/${item.id}`"
                  class="text-primary underline"
                >
                  {{ item.workDate }}
                </NuxtLink>
              </td>
              <td class="p-2">{{ item.employeeName }}</td>
              <td class="p-2">{{ actualStatusLabel(item.status) }}</td>
              <td class="p-2">
                {{
                  item.differenceType
                    ? differenceTypeLabel(item.differenceType)
                    : "-"
                }}
              </td>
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
    actualStatusLabel,
    differenceTypeLabel,
    type WorkActualError,
    type WorkActualList,
    type WorkActualSearchCondition,
  } from "~/composables/useWorkActualApi";
  import { EmployeePolicies } from "~/constants/generated/Employee";
  import {
    WorkActualDifferenceType,
    WorkActualPolicies,
    WorkActualStatus,
  } from "~/constants/generated/WorkActual";

  // SCR-WRK-111 勤務実績の一覧画面
  definePageMeta({ middleware: "auth" });

  const PAGE_SIZE = 20;
  // USelect は空文字の値を選択肢にできないため、「すべて」に専用の値を使う
  const ALL = "all";
  const toItems = (values: string[], label: (value: string) => string) => [
    { label: "すべて", value: ALL },
    ...values.map((value) => ({ label: label(value), value })),
  ];
  const statusItems = toItems(
    Object.values(WorkActualStatus),
    actualStatusLabel
  );
  const differenceTypeItems = toItems(
    Object.values(WorkActualDifferenceType),
    differenceTypeLabel
  );

  const api = useWorkActualApi();
  const { can, hasTarget, loaded, ownEmployee, permissionErrors } =
    usePermissions();
  // 登録できる従業員がいる
  const canRegister = computed(() =>
    hasTarget(WorkActualPolicies.AllEmployees)
  );
  const input = reactive<WorkActualSearchCondition>({
    from: "",
    to: "",
    employeeId: "",
    status: ALL,
    differenceType: ALL,
  });
  // 最後に検索した条件。ページ送りでは入力中の値ではなく、こちらを使う
  let applied = toCondition();
  const page = ref(1);
  const result = ref<WorkActualList>();
  const errors = ref<WorkActualError[]>([]);
  const loading = ref(false);

  const pageCount = computed(() =>
    Math.ceil((result.value?.totalCount ?? 0) / PAGE_SIZE)
  );

  onMounted(() => load(1));

  function toCondition(): WorkActualSearchCondition {
    return {
      ...input,
      status: input.status === ALL ? "" : input.status,
      differenceType: input.differenceType === ALL ? "" : input.differenceType,
    };
  }

  // 検索ボタン: 入力した条件で 1 ページ目から表示する
  function search() {
    applied = toCondition();
    return load(1);
  }

  // 一覧取得(OP-WRK-111)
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
