<template>
  <div class="space-y-4 p-4">
    <h1 class="text-xl font-bold">勤務実績</h1>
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
        <dd data-testid="status">{{ actualStatusLabel(view.status) }}</dd>
        <dt class="text-muted">差異区分</dt>
        <dd data-testid="difference-type">
          {{ differenceTypeLabel(view.differenceType) }}
        </dd>
        <dt class="text-muted">予定の時間帯</dt>
        <dd data-testid="scheduled-details">
          <ul v-if="view.scheduledDetails.length > 0">
            <li v-for="(line, index) in view.scheduledDetails" :key="index">
              {{ line.startTime }} -
              {{ line.endTime }}
            </li>
          </ul>
          <template v-else>確定済みの予定はありません</template>
        </dd>
        <template v-if="view.confirmedBy">
          <dt class="text-muted">確定者</dt>
          <dd data-testid="confirmed-by">{{ view.confirmedBy }}</dd>
        </template>
      </dl>
      <form ref="detailsForm" @submit.prevent>
        <fieldset>
          <legend class="mb-1 text-sm font-medium">明細(開始・終了)</legend>
          <WorkScheduleDetailsEditor
            v-model="details"
            :readonly="!isEditable"
          />
        </fieldset>
      </form>
      <UFormField label="理由" name="reason">
        <UInput
          v-model="reason"
          class="w-full max-w-md"
          :disabled="!isEditable"
        />
      </UFormField>
      <div class="flex gap-2">
        <UButton
          color="neutral"
          variant="outline"
          :disabled="!isEditable || busy"
          @click="save"
          >保存</UButton
        >
        <UButton :disabled="!canConfirm || busy" @click="confirm">
          確定
        </UButton>
        <UButton
          v-if="view.status === WorkActualStatus.Confirmed"
          color="warning"
          variant="outline"
          :disabled="!can(WorkActualPolicies.Unconfirm) || busy"
          @click="unconfirm"
        >
          確定解除
        </UButton>
      </div>
    </template>
    <UButton to="/work-actuals" color="neutral" variant="outline">
      戻る
    </UButton>
  </div>
</template>

<script setup lang="ts">
  import {
    actualStatusLabel,
    differenceTypeLabel,
    type WorkActualDetailInput,
    type WorkActualDetailView,
    type WorkActualError,
  } from "~/composables/useWorkActualApi";
  import {
    WorkActualErrors,
    WorkActualPolicies,
    WorkActualStatus,
  } from "~/constants/generated/WorkActual";

  // SCR-WRK-110 勤務実績の登録画面(詳細モード)
  definePageMeta({ middleware: "auth" });

  const api = useWorkActualApi();
  const { can, permissionErrors } = usePermissions();
  const id = Number(useRoute().params.id);
  const view = ref<WorkActualDetailView>();
  const details = ref<WorkActualDetailInput[]>([]);
  const savedDetails = ref("[]");
  const reason = ref("");
  const errors = ref<WorkActualError[]>([]);
  const conflict = ref(false);
  const busy = ref(false);
  const detailsForm = useTemplateRef<HTMLFormElement>("detailsForm");

  const isEditable = computed(
    () => view.value?.status === WorkActualStatus.InProgress
  );
  const dirty = computed(
    () => JSON.stringify(details.value) !== savedDetails.value
  );
  // 確定ボタン: 確定できる役割があり、状態=入力中、かつ明細1件以上。未保存の変更があるときは保存を先に促す
  const canConfirm = computed(
    () =>
      can(WorkActualPolicies.Confirm) &&
      isEditable.value &&
      details.value.length > 0 &&
      !dirty.value
  );

  onMounted(reload);

  // 初期表示(OP-WRK-110)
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
    reason.value = result.data.reason ?? "";
  }

  // 失敗時はエラー表示。排他エラー(WRK-E111)のときは再読込を促す
  async function run(
    action: () => Promise<{ ok: boolean; errors?: WorkActualError[] }>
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
          (e) => e.code === WorkActualErrors.ConcurrencyConflict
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

  // 保存ボタン(OP-WRK-102)
  async function save() {
    // 時刻の書き方が違う欄があれば、保存せずにその欄を示す
    if (!detailsForm.value?.reportValidity()) return;
    await run(() =>
      api.change(id, {
        rowVersion: view.value!.rowVersion,
        details: details.value,
        reason: reason.value || null,
      })
    );
  }

  // 確定ボタン(OP-WRK-103)。理由は保存していなくても、入力した内容で確定する
  const confirm = () =>
    run(() =>
      api.confirm(id, {
        rowVersion: view.value!.rowVersion,
        reason: reason.value || null,
      })
    );

  // 確定解除ボタン(OP-WRK-104)
  const unconfirm = () =>
    run(() => api.unconfirm(id, { rowVersion: view.value!.rowVersion }));
</script>
