<template>
  <UModal :open="isOpen" :title="title" @update:open="closeModal">
    <template #body>
      <pre class="overflow-x-auto text-sm">{{ message }}</pre>
    </template>
  </UModal>
</template>

<script setup>
  defineProps({
    isOpen: {
      type: Boolean,
      required: true,
    },
    title: {
      type: String,
      required: false,
      default: "",
    },
    message: {
      type: String,
      required: false,
      default: "",
    },
  });

  const emit = defineEmits(["close"]);
  const closeModal = () => {
    emit("close");
  };
</script>
