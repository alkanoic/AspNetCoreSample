<template>
  <div>
    <div class="flex gap-2">
      <UButton @click="increment()">increment</UButton>
      <UButton color="secondary" @click="reset()">reset</UButton>
    </div>
    <div>count: {{ counterStore.count }}</div>
    <div>double: {{ counterStore.double }}</div>
  </div>
</template>

<script lang="ts" setup>
  import { useCounterStore } from "@/store/counter";
  /** store */
  const counterStore = useCounterStore();
  /**
   * increment実行
   */
  function increment() {
    counterStore.increment();
  }
  /**
   * storeの状態をリセット
   */
  function reset() {
    counterStore.$reset();
  }
</script>
