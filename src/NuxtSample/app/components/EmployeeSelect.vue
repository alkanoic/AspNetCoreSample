<template>
  <div class="flex flex-wrap items-end gap-4">
    <UFormField
      label="従業員"
      name="employeeId"
      :required="!allowAll"
      :error="error || searchError || false"
    >
      <USelectMenu
        v-model="employeeId"
        v-model:search-term="keyword"
        :items="items"
        value-key="value"
        ignore-filter
        :search-input="
          searchable ? { placeholder: '従業員番号か氏名で検索' } : false
        "
        :loading="loading"
        :disabled="!loaded"
        class="w-72"
        @update:open="(open: boolean) => open && load()"
      >
        <template #default>
          <span class="truncate">{{ selectedLabel }}</span>
        </template>
        <template #empty>該当する従業員はいません</template>
      </USelectMenu>
    </UFormField>
    <UFormField
      v-if="searchable"
      label="退職した従業員も含める"
      name="includeRetired"
    >
      <UCheckbox v-model="includeRetired" />
    </UFormField>
  </div>
</template>

<script setup lang="ts">
  import {
    employeeLabel,
    type EmployeeOption,
  } from "~/composables/useEmployeeApi";

  // 従業員の選択。検索できる人は従業員の一覧(OP-EMP-011)から、ほかの人は本人だけから選ぶ

  const props = defineProps<{
    /** 権限を取得し終えたか。終えるまでは選べない */
    loaded: boolean;
    /** 本人の従業員 */
    own?: EmployeeOption | undefined;
    /** 従業員を検索できるか */
    searchable: boolean;
    /** 「すべて」を選べるようにするか(検索条件で使う) */
    allowAll?: boolean;
    error?: string;
  }>();
  /** 選んだ従業員の ID。選んでいないときと「すべて」は空文字 */
  const model = defineModel<string>({ required: true });

  const PAGE_SIZE = 20;
  const SEARCH_DELAY = 300;
  // 選択肢には空文字の値を使えないため、「すべて」に専用の値を使う
  const ALL = "all";

  const api = useEmployeeApi();
  const keyword = ref("");
  const includeRetired = ref(false);
  const found = ref<EmployeeOption[]>([]);
  const restCount = ref(0);
  const loading = ref(false);
  const searchError = ref("");
  // 検索し直して選択肢から消えても、選んだ従業員の名前を表示できるように覚えておく
  const labels = reactive(new Map<string, string>());

  const employeeId = computed({
    get: () => model.value || (props.allowAll ? ALL : ""),
    set: (value) => {
      model.value = !value || value === ALL ? "" : value;
    },
  });
  const options = computed(() =>
    props.searchable ? found.value : props.own ? [props.own] : []
  );
  const items = computed(() => [
    ...(props.allowAll ? [{ label: "すべて", value: ALL }] : []),
    ...options.value.map(({ id, label }) => ({ label, value: String(id) })),
    ...(props.searchable && restCount.value > 0
      ? [
          {
            type: "label" as const,
            label: `ほかに${restCount.value}人います。検索して絞り込んでください`,
            value: "rest",
          },
        ]
      : []),
  ]);
  const selectedLabel = computed(() =>
    model.value
      ? (labels.get(model.value) ?? "")
      : props.allowAll
        ? "すべて"
        : "選択してください"
  );

  watch(options, (values) =>
    values.forEach(({ id, label }) => labels.set(String(id), label))
  );
  watch(
    () => props.own,
    (own) => own && labels.set(String(own.id), own.label),
    { immediate: true }
  );

  let timer: ReturnType<typeof setTimeout> | undefined;
  watch(keyword, () => {
    clearTimeout(timer);
    timer = setTimeout(load, SEARCH_DELAY);
  });
  watch(includeRetired, () => load());
  onBeforeUnmount(() => clearTimeout(timer));

  // 続けて検索したときに、先の検索の遅い応答で上書きしない
  let latest = 0;
  async function load() {
    if (!props.searchable) return;
    const current = ++latest;
    loading.value = true;
    try {
      const result = await api.list(
        { keyword: keyword.value, includeRetired: includeRetired.value },
        1,
        PAGE_SIZE
      );
      if (current !== latest) return;
      searchError.value = result.ok
        ? ""
        : result.errors.map((e) => e.message).join(" ");
      found.value = result.ok
        ? result.data.items.map((e) => ({ id: e.id, label: employeeLabel(e) }))
        : [];
      restCount.value = result.ok
        ? result.data.totalCount - result.data.items.length
        : 0;
    } finally {
      if (current === latest) loading.value = false;
    }
  }
</script>
