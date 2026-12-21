<template>
  <ul v-if="errors.length > 0" class="text-error" role="alert">
    <li v-for="(error, index) in errors" :key="index">
      [{{ error.code }}] {{ error.message }}
    </li>
  </ul>
</template>

<script setup lang="ts">
  import type { WorkScheduleError } from "~/composables/useWorkScheduleApi";

  defineProps<{ errors: WorkScheduleError[] }>();
</script>
