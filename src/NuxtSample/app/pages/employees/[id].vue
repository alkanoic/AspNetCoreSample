<template>
  <div class="space-y-4 p-4">
    <h1 class="text-xl font-bold">従業員</h1>
    <ApiErrors :errors="errors.length > 0 ? errors : permissionErrors" />
    <UAlert v-if="conflict" role="alertdialog" color="warning" variant="subtle">
      <template #description>
        他のユーザーにより更新されています。再読込してください。
      </template>
      <template #actions>
        <UButton color="warning" size="sm" @click="reload">再読込</UButton>
      </template>
    </UAlert>
    <template v-if="view">
      <form class="space-y-4" @submit.prevent="save">
        <UFormField label="従業員番号" name="employeeNumber" required>
          <UInput v-model="input.employeeNumber" required />
        </UFormField>
        <UFormField label="氏名" name="employeeName" required>
          <UInput v-model="input.employeeName" required />
        </UFormField>
        <UFormField label="退職日" name="retirementDate">
          <UInput v-model="input.retirementDate" type="date" />
        </UFormField>
        <UButton type="submit" :disabled="!canManage || busy">保存</UButton>
      </form>
      <form
        class="border-default space-y-4 border-t pt-4"
        @submit.prevent="linkUser"
      >
        <dl class="grid grid-cols-[max-content_1fr] gap-x-6 gap-y-2">
          <dt class="text-muted">結び付いているユーザー名</dt>
          <dd data-testid="login-user-name">
            {{ view.loginUserName ?? "なし" }}
          </dd>
        </dl>
        <UFormField label="ユーザー名" name="loginUserName" required>
          <UInput v-model="loginUserName" autocomplete="off" required />
        </UFormField>
        <div class="flex gap-2">
          <UButton type="submit" :disabled="!canManage || dirty || busy">
            結び付ける
          </UButton>
          <UButton
            color="warning"
            variant="outline"
            :disabled="!canManage || !view.loginUserName || dirty || busy"
            @click="unlinkUser"
          >
            解除
          </UButton>
        </div>
      </form>
    </template>
    <UButton to="/employees" color="neutral" variant="outline">戻る</UButton>
  </div>
</template>

<script setup lang="ts">
  import type { ApiErrorItem, ApiResult } from "~/api/apiResult";
  import type { EmployeeDetailView } from "~/composables/useEmployeeApi";
  import {
    EmployeeErrors,
    EmployeePolicies,
  } from "~/constants/generated/Employee";

  // SCR-EMP-010 従業員の登録画面(詳細モード)
  definePageMeta({ middleware: "auth" });

  const api = useEmployeeApi();
  const { can, permissionErrors } = usePermissions();
  const id = Number(useRoute().params.id);
  const view = ref<EmployeeDetailView>();
  const input = reactive({
    employeeNumber: "",
    employeeName: "",
    retirementDate: "",
  });
  const saved = ref("");
  const loginUserName = ref("");
  const errors = ref<ApiErrorItem[]>([]);
  const conflict = ref(false);
  const busy = ref(false);

  const canManage = computed(() => can(EmployeePolicies.Manage));
  const dirty = computed(() => JSON.stringify(input) !== saved.value);

  onMounted(reload);

  // 初期表示(OP-EMP-010)
  async function reload() {
    errors.value = [];
    conflict.value = false;
    const result = await api.get(id);
    if (!result.ok) {
      errors.value = result.errors;
      return;
    }
    view.value = result.data;
    input.employeeNumber = result.data.employeeNumber;
    input.employeeName = result.data.employeeName;
    input.retirementDate = result.data.retirementDate ?? "";
    saved.value = JSON.stringify(input);
  }

  // 成功したら true。失敗時はエラー表示。排他エラー(EMP-E010)のときは再読込を促す
  async function run(action: () => Promise<ApiResult<unknown>>) {
    errors.value = [];
    conflict.value = false;
    busy.value = true;
    try {
      const result = await action();
      if (result.ok) {
        await reload();
        return true;
      }
      if (
        result.errors.some((e) => e.code === EmployeeErrors.ConcurrencyConflict)
      ) {
        conflict.value = true;
      } else {
        errors.value = result.errors;
      }
      return false;
    } finally {
      busy.value = false;
    }
  }

  // 保存ボタン(OP-EMP-002)
  const save = () =>
    run(() =>
      api.change(id, {
        rowVersion: view.value!.rowVersion,
        employeeNumber: input.employeeNumber,
        employeeName: input.employeeName,
        retirementDate: input.retirementDate || null,
      })
    );

  // 結び付けるボタン(OP-EMP-003)。ユーザーがいるかどうかは WebApi が判定する
  async function linkUser() {
    const linked = await run(() =>
      api.linkUser(id, {
        rowVersion: view.value!.rowVersion,
        loginUserName: loginUserName.value,
      })
    );
    if (linked) loginUserName.value = "";
  }

  // 解除ボタン(OP-EMP-004)
  const unlinkUser = () =>
    run(() => api.unlinkUser(id, { rowVersion: view.value!.rowVersion }));
</script>
