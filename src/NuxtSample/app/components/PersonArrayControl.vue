<template>
  <div>
    <h2>PersonArray</h2>
    <div v-for="(person, index) in people" :key="index">
      <PersonControl :person="person" />
    </div>
  </div>
</template>

<script setup lang="ts">
  import type { PersonProps } from "~/components/PersonControl.vue";

  defineProps<{ people: PersonProps[] }>();
</script>
