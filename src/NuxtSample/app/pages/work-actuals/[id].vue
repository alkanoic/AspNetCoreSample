<template>
  <div class="p-4">
    <h1 class="text-xl font-bold">勤務実績</h1>
    <WorkScheduleErrors :errors="errors" />
    <div v-if="conflict" class="alert alert-warning" role="alertdialog">
      <span>他のユーザーにより更新されています。再読込してください。</span>
      <button type="button" class="btn btn-sm" @click="reload">再読込</button>
    </div>
    <template v-if="view">
      <dl>
        <dt>従業員</dt>
        <dd data-testid="employee">{{ view.employeeName }}</dd>
        <dt>勤務日</dt>
        <dd data-testid="work-date">{{ view.workDate }}</dd>
        <dt>状態</dt>
        <dd data-testid="status">{{ actualStatusLabel(view.status) }}</dd>
        <dt>差異区分</dt>
        <dd data-testid="difference-type">
          {{ differenceTypeLabel(view.differenceType) }}
        </dd>
        <dt>予定の時間帯</dt>
        <dd data-testid="scheduled-details">
          <ul v-if="view.scheduledDetails.length > 0">
            <li v-for="(line, index) in view.scheduledDetails" :key="index">
              {{ toInputTime(line.startTime) }} -
              {{ toInputTime(line.endTime) }}
            </li>
          </ul>
          <template v-else>確定済みの予定はありません</template>
        </dd>
        <template v-if="view.confirmedBy">
          <dt>確定者</dt>
          <dd data-testid="confirmed-by">{{ view.confirmedBy }}</dd>
        </template>
      </dl>
      <div class="form-control">
        <span class="label">明細(開始・終了)</span>
        <WorkScheduleDetailsEditor v-model="details" :readonly="!isEditable" />
      </div>
      <div class="form-control">
        <label class="label" for="reason">理由</label>
        <input
          id="reason"
          v-model="reason"
          type="text"
          class="input input-bordered"
          :disabled="!isEditable"
        />
      </div>
      <div class="mt-4 flex gap-2">
        <button
          type="button"
          class="btn btn-primary"
          :disabled="!isEditable || busy"
          @click="save"
        >
          保存
        </button>
        <button
          type="button"
          class="btn btn-secondary"
          :disabled="!canConfirm || busy"
          @click="confirm"
        >
          確定
        </button>
      </div>
    </template>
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
  import { toInputTime } from "~/composables/useWorkScheduleApi";
  import {
    WorkActualErrors,
    WorkActualStatus,
  } from "~/constants/generated/WorkActual";

  // SCR-WRK-110 勤務実績の登録画面(詳細モード)
  definePageMeta({ middleware: "auth" });

  const api = useWorkActualApi();
  const id = Number(useRoute().params.id);
  const view = ref<WorkActualDetailView>();
  const details = ref<WorkActualDetailInput[]>([]);
  const savedDetails = ref("[]");
  const reason = ref("");
  const errors = ref<WorkActualError[]>([]);
  const conflict = ref(false);
  const busy = ref(false);

  const isEditable = computed(
    () => view.value?.status === WorkActualStatus.InProgress
  );
  const dirty = computed(
    () => JSON.stringify(details.value) !== savedDetails.value
  );
  // 確定ボタン: 状態=入力中、かつ明細1件以上。未保存の変更があるときは保存を先に促す
  const canConfirm = computed(
    () => isEditable.value && details.value.length > 0 && !dirty.value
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
      startTime: toInputTime(d.startTime),
      endTime: toInputTime(d.endTime),
    }));
    savedDetails.value = JSON.stringify(details.value);
    // 入力中は理由が保存されていないため、保存や再読込で入力を消さない
    if (result.data.status !== WorkActualStatus.InProgress) {
      reason.value = result.data.reason ?? "";
    }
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
  const save = () =>
    run(() =>
      api.change(id, {
        rowVersion: view.value!.rowVersion,
        details: details.value,
      })
    );

  // 確定ボタン(OP-WRK-103)
  const confirm = () =>
    run(() =>
      api.confirm(id, {
        rowVersion: view.value!.rowVersion,
        reason: reason.value || null,
      })
    );
</script>
