<template>
  <div class="space-y-2">
    <table>
      <thead>
        <tr class="text-muted text-left text-sm">
          <th class="pr-2 font-medium">開始</th>
          <th class="pr-2 font-medium">終了</th>
          <th v-if="!readonly" />
        </tr>
      </thead>
      <tbody>
        <tr v-for="(row, index) in model" :key="index">
          <td class="py-1 pr-2">
            <UInput
              v-model="row.startTime"
              type="time"
              :aria-label="`開始時刻 ${index + 1}`"
              :disabled="readonly"
            />
          </td>
          <td class="py-1 pr-2">
            <UInput
              v-model="row.endTime"
              type="time"
              :aria-label="`終了時刻 ${index + 1}`"
              :disabled="readonly"
            />
          </td>
          <td v-if="!readonly" class="py-1">
            <UButton
              color="error"
              variant="ghost"
              size="sm"
              :aria-label="`明細 ${index + 1} を削除`"
              @click="remove(index)"
            >
              削除
            </UButton>
          </td>
        </tr>
        <tr v-if="model.length === 0">
          <td colspan="3" class="text-muted py-1">明細はありません</td>
        </tr>
      </tbody>
    </table>
    <UButton
      v-if="!readonly"
      color="neutral"
      variant="outline"
      size="sm"
      @click="add"
    >
      行追加
    </UButton>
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
