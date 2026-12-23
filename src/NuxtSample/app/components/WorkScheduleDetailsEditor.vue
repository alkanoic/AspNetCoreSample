<template>
  <div>
    <table class="table w-full">
      <thead>
        <tr>
          <th>開始</th>
          <th>終了</th>
          <th v-if="!readonly" />
        </tr>
      </thead>
      <tbody>
        <tr v-for="(row, index) in model" :key="index">
          <td>
            <input
              v-model="row.startTime"
              type="time"
              class="input input-bordered"
              :aria-label="`開始時刻 ${index + 1}`"
              :disabled="readonly"
            />
          </td>
          <td>
            <input
              v-model="row.endTime"
              type="time"
              class="input input-bordered"
              :aria-label="`終了時刻 ${index + 1}`"
              :disabled="readonly"
            />
          </td>
          <td v-if="!readonly">
            <button
              type="button"
              class="btn btn-sm"
              :aria-label="`明細 ${index + 1} を削除`"
              @click="remove(index)"
            >
              削除
            </button>
          </td>
        </tr>
        <tr v-if="model.length === 0">
          <td colspan="3">明細はありません</td>
        </tr>
      </tbody>
    </table>
    <button v-if="!readonly" type="button" class="btn btn-sm" @click="add">
      行追加
    </button>
  </div>
</template>

<script setup lang="ts">
  import type { WorkScheduleDetailInput } from "~/composables/useWorkScheduleApi";

  // 勤務予定と勤務実績の明細(開始・終了)の行編集。SCR-WRK-010 と SCR-WRK-110 の「明細(開始・終了)」
  const model = defineModel<WorkScheduleDetailInput[]>({ required: true });
  defineProps<{ readonly?: boolean }>();

  function add() {
    model.value = [...model.value, { startTime: "", endTime: "" }];
  }

  function remove(index: number) {
    model.value = model.value.filter((_, i) => i !== index);
  }
</script>
