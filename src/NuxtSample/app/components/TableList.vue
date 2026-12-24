<template>
  <UTable :columns="columns" :data="rows" />
</template>

<script setup lang="ts">
  const props = defineProps<{
    headers: string[];
    rows: Record<string, unknown>[];
  }>();

  const columns = computed(() =>
    props.headers.map((header) => ({ accessorKey: header, header }))
  );
</script>
