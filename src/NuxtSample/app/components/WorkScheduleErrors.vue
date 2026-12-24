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
  import type { WorkScheduleError } from "~/composables/useWorkScheduleApi";

  defineProps<{ errors: WorkScheduleError[] }>();
</script>
