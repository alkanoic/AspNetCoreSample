<template>
  <div>
    <div class="flex gap-2">
      <UButton @click="increment()">increment</UButton>
      <UButton color="secondary" @click="reset()">reset</UButton>
    </div>
    <div>count: {{ counter }}</div>
    <div>double: {{ double }}</div>
  </div>
</template>

<script setup lang="ts">
  const counter = ref(0);
  const double = ref(0);

  function increment() {
    counter.value += 1;
    double.value += 2;
  }

  function reset() {
    counter.value = 0;
    double.value = 0;
  }
</script>
