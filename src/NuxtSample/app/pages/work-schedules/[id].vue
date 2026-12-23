<template>
  <div class="p-4">
    <h1 class="text-xl font-bold">勤務予定</h1>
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
        <dd data-testid="status">{{ statusLabel(view.status) }}</dd>
        <template v-if="view.confirmedBy">
          <dt>確定者</dt>
          <dd data-testid="confirmed-by">{{ view.confirmedBy }}</dd>
        </template>
      </dl>
      <div class="form-control">
        <span class="label">明細(開始・終了)</span>
        <WorkScheduleDetailsEditor v-model="details" :readonly="!isDraft" />
      </div>
      <div class="mt-4 flex gap-2">
        <button
          type="button"
          class="btn btn-primary"
          :disabled="!isDraft || busy"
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
    <div class="mt-4">
      <NuxtLink to="/work-schedules" class="btn">戻る</NuxtLink>
    </div>
  </div>
</template>

<script setup lang="ts">
  import {
    statusLabel,
    toInputTime,
    type WorkScheduleDetailInput,
    type WorkScheduleDetailView,
    type WorkScheduleError,
  } from "~/composables/useWorkScheduleApi";
  import {
    WorkScheduleErrors,
    WorkScheduleStatus,
  } from "~/constants/generated/WorkSchedule";

  // SCR-WRK-010 勤務予定の登録画面(詳細モード)
  definePageMeta({ middleware: "auth" });

  const api = useWorkScheduleApi();
  const id = Number(useRoute().params.id);
  const view = ref<WorkScheduleDetailView>();
  const details = ref<WorkScheduleDetailInput[]>([]);
  const savedDetails = ref("[]");
  const errors = ref<WorkScheduleError[]>([]);
  const conflict = ref(false);
  const busy = ref(false);

  const isDraft = computed(
    () => view.value?.status === WorkScheduleStatus.Draft
  );
  const dirty = computed(
    () => JSON.stringify(details.value) !== savedDetails.value
  );
  // 確定ボタン: 状態=下書き、かつ明細1件以上。未保存の変更があるときは保存を先に促す
  const canConfirm = computed(
    () => isDraft.value && details.value.length > 0 && !dirty.value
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
      startTime: toInputTime(d.startTime),
      endTime: toInputTime(d.endTime),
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
  const save = () =>
    run(() =>
      api.change(id, {
        rowVersion: view.value!.rowVersion,
        details: details.value,
      })
    );

  // 確定ボタン(OP-WRK-003)
  const confirm = () =>
    run(() => api.confirm(id, { rowVersion: view.value!.rowVersion }));
</script>
