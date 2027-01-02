<template>
  <div class="space-y-4 p-4">
    <h1 class="text-xl font-bold">従業員の一覧</h1>
    <ApiErrors :errors="errors.length > 0 ? errors : permissionErrors" />
    <UButton to="/employees/new" :disabled="!can(EmployeePolicies.Manage)"
      >新規登録</UButton
    >
    <form class="flex flex-wrap items-end gap-4" @submit.prevent="search">
      <UFormField label="従業員番号か氏名" name="keyword">
        <UInput v-model="input.keyword" />
      </UFormField>
      <UFormField label="退職した従業員も含める" name="includeRetired">
        <UCheckbox v-model="input.includeRetired" />
      </UFormField>
      <UButton type="submit" :disabled="loading">検索</UButton>
    </form>
    <template v-if="result">
      <p data-testid="total-count">{{ result.totalCount }}件</p>
      <p v-if="result.totalCount === 0">該当する従業員はいません</p>
      <template v-else>
        <table class="w-full text-left">
          <thead class="text-muted text-sm">
            <tr>
              <th class="p-2 font-medium">従業員番号</th>
              <th class="p-2 font-medium">氏名</th>
              <th class="p-2 font-medium">退職日</th>
              <th class="p-2 font-medium">結び付いているユーザー名</th>
            </tr>
          </thead>
          <tbody class="divide-default border-default divide-y border-y">
            <tr
              v-for="item in result.items"
              :key="item.id"
              data-testid="employee-row"
            >
              <td class="p-2">
                <NuxtLink
                  :to="`/employees/${item.id}`"
                  class="text-primary underline"
                >
                  {{ item.employeeNumber }}
                </NuxtLink>
              </td>
              <td class="p-2">{{ item.employeeName }}</td>
              <td class="p-2">{{ item.retirementDate ?? "-" }}</td>
              <td class="p-2">{{ item.loginUserName ?? "-" }}</td>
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
  import type { ApiErrorItem } from "~/api/apiResult";
  import type {
    EmployeeList,
    EmployeeSearchCondition,
  } from "~/composables/useEmployeeApi";
  import { EmployeePolicies } from "~/constants/generated/Employee";

  // SCR-EMP-011 従業員の一覧画面
  definePageMeta({ middleware: "auth" });

  const PAGE_SIZE = 20;

  const api = useEmployeeApi();
  const { can, permissionErrors } = usePermissions();
  const input = reactive<EmployeeSearchCondition>({
    keyword: "",
    includeRetired: false,
  });
  // 最後に検索した条件。ページ送りでは入力中の値ではなく、こちらを使う
  let applied = { ...input };
  const page = ref(1);
  const result = ref<EmployeeList>();
  const errors = ref<ApiErrorItem[]>([]);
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

  // 一覧取得(OP-EMP-011)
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
