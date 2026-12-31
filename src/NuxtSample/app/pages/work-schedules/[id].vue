<template>
  <div class="space-y-4 p-4">
    <h1 class="text-xl font-bold">勤務予定</h1>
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
      <dl class="grid grid-cols-[max-content_1fr] gap-x-6 gap-y-2">
        <dt class="text-muted">従業員</dt>
        <dd data-testid="employee">{{ view.employeeName }}</dd>
        <dt class="text-muted">勤務日</dt>
        <dd data-testid="work-date">{{ view.workDate }}</dd>
        <dt class="text-muted">状態</dt>
        <dd data-testid="status">{{ statusLabel(view.status) }}</dd>
        <template v-if="view.confirmedBy">
          <dt class="text-muted">確定者</dt>
          <dd data-testid="confirmed-by">{{ view.confirmedBy }}</dd>
        </template>
      </dl>
      <form ref="detailsForm" @submit.prevent>
        <fieldset>
          <legend class="mb-1 text-sm font-medium">明細(開始・終了)</legend>
          <WorkScheduleDetailsEditor v-model="details" :readonly="!isDraft" />
        </fieldset>
      </form>
      <div class="flex gap-2">
        <UButton
          color="neutral"
          variant="outline"
          :disabled="!isDraft || busy"
          @click="save"
          >保存</UButton
        >
        <UButton :disabled="!canConfirm || busy" @click="confirm">
          確定
        </UButton>
        <UButton
          v-if="view.status === WorkScheduleStatus.Confirmed"
          color="warning"
          variant="outline"
          :disabled="!can(WorkSchedulePolicies.Unconfirm) || busy"
          @click="unconfirm"
        >
          確定解除
        </UButton>
      </div>
    </template>
    <UButton to="/work-schedules" color="neutral" variant="outline">
      戻る
    </UButton>
  </div>
</template>

<script setup lang="ts">
  import {
    statusLabel,
    type WorkScheduleDetailInput,
    type WorkScheduleDetailView,
    type WorkScheduleError,
  } from "~/composables/useWorkScheduleApi";
  import {
    WorkScheduleErrors,
    WorkSchedulePolicies,
    WorkScheduleStatus,
  } from "~/constants/generated/WorkSchedule";

  // SCR-WRK-010 勤務予定の登録画面(詳細モード)
  definePageMeta({ middleware: "auth" });

  const api = useWorkScheduleApi();
  const { can, permissionErrors } = usePermissions();
  const id = Number(useRoute().params.id);
  const view = ref<WorkScheduleDetailView>();
  const details = ref<WorkScheduleDetailInput[]>([]);
  const savedDetails = ref("[]");
  const errors = ref<WorkScheduleError[]>([]);
  const conflict = ref(false);
  const busy = ref(false);
  const detailsForm = useTemplateRef<HTMLFormElement>("detailsForm");

  const isDraft = computed(
    () => view.value?.status === WorkScheduleStatus.Draft
  );
  const dirty = computed(
    () => JSON.stringify(details.value) !== savedDetails.value
  );
  // 確定ボタン: 確定できる役割があり、状態=下書き、かつ明細1件以上。未保存の変更があるときは保存を先に促す
  const canConfirm = computed(
    () =>
      can(WorkSchedulePolicies.Confirm) &&
      isDraft.value &&
      details.value.length > 0 &&
      !dirty.value
  );

  onMounted(reload);

  // 初期表示(OP-WRK-010)
  async function reload() {
    errors.value = [];
    conflict.value = false;
    const result = await api.get(id);
    if (!result.ok) {
      errors.value = result.errors;
      return;
    }
    view.value = result.data;
    details.value = result.data.details.map((d) => ({
      startTime: d.startTime,
      endTime: d.endTime,
    }));
    savedDetails.value = JSON.stringify(details.value);
  }

  // 失敗時はエラー表示。排他エラー(WRK-E011)のときは再読込を促す
  async function run(
    action: () => Promise<{ ok: boolean; errors?: WorkScheduleError[] }>
  ) {
    errors.value = [];
    conflict.value = false;
    busy.value = true;
    try {
      const result = await action();
      if (result.ok) {
        await reload();
      } else if (
        result.errors?.some(
          (e) => e.code === WorkScheduleErrors.ConcurrencyConflict
        )
      ) {
        conflict.value = true;
      } else {
        errors.value = result.errors ?? [];
      }
    } finally {
      busy.value = false;
    }
  }

  // 保存ボタン(OP-WRK-002)
  async function save() {
    // 時刻の書き方が違う欄があれば、保存せずにその欄を示す
    if (!detailsForm.value?.reportValidity()) return;
    await run(() =>
      api.change(id, {
        rowVersion: view.value!.rowVersion,
        details: details.value,
      })
    );
  }

  // 確定ボタン(OP-WRK-003)
  const confirm = () =>
    run(() => api.confirm(id, { rowVersion: view.value!.rowVersion }));

  // 確定解除ボタン(OP-WRK-004)。実績の有無は WebApi が判定する
  const unconfirm = () =>
    run(() => api.unconfirm(id, { rowVersion: view.value!.rowVersion }));
</script>
