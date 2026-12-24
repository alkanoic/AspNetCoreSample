<template>
  <UTable v-model:expanded="expanded" :columns="columns" :data="people">
    <template #index-cell="{ row }">{{ row.index + 1 }}</template>
    <template #actions-cell="{ row }">
      <UButton size="sm" @click="row.toggleExpanded()">Details</UButton>
    </template>
    <template #expanded="{ row }">
      <pre>{{ JSON.stringify(row.original, null, 2) }}</pre>
    </template>
  </UTable>
</template>

<script setup lang="ts">
  const columns = [
    { id: "index", header: "" },
    { accessorKey: "name", header: "Name" },
    { accessorKey: "job", header: "Job" },
    { accessorKey: "favoriteColor", header: "Favorite Color" },
    { id: "actions", header: "" },
  ];

  const people = ref([
    {
      name: "Cy Ganderton",
      job: "Quality Control Specialist",
      favoriteColor: "Blue",
    },
    {
      name: "Hart Hagerty",
      job: "Desktop Support Technician",
      favoriteColor: "Purple",
    },
    { name: "Brice Swyre", job: "Tax Accountant", favoriteColor: "Red" },
  ]);

  // 詳細を開いている行
  const expanded = ref<Record<string, boolean>>({});
</script>
