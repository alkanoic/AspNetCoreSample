<template>
  <UAccordion type="multiple" :items="items" />
</template>

<script setup lang="ts">
  const label = "Click to open or close this one";
  const items = ref([
    { label, content: "hello1" },
    { label, content: "hello2" },
    { label, content: "hello3" },
  ]);
</script>
