<template>
  <UAlert v-if="errors.length > 0" role="alert" color="error" variant="subtle">
    <template #description>
      <ul>
        <li v-for="(error, index) in errors" :key="index">
          [{{ error.code }}] {{ error.message }}
        </li>
      </ul>
    </template>
  </UAlert>
</template>

<script setup lang="ts">
  import type { ApiErrorItem } from "~/api/apiResult";

  // WebApi の業務エラーの表示。名前を生成した定数(WorkScheduleErrors など)と同じにしない。
  // 同じ名前を画面で import すると、部品ではなく定数が使われて何も表示されない

  defineProps<{ errors: ApiErrorItem[] }>();
</script>
