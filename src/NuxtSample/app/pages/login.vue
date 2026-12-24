<template>
  <div class="flex min-h-full items-center justify-center">
    <UCard class="w-96">
      <template #header>
        <h2 class="text-lg font-semibold">Login</h2>
      </template>
      <form class="space-y-4" @submit.prevent="login">
        <p v-if="error" class="text-error">{{ error }}</p>
        <UFormField label="Username" name="username">
          <UInput
            v-model="username"
            placeholder="username"
            class="w-full"
            required
          />
        </UFormField>
        <UFormField label="Password" name="password">
          <UInput
            v-model="password"
            type="password"
            placeholder="password"
            class="w-full"
            required
          />
        </UFormField>
        <UButton type="submit" block>Login</UButton>
      </form>
    </UCard>
  </div>
</template>

<script setup lang="ts">
  import { useAuthStore } from "~/store/authStore";

  const authStore = useAuthStore();
  const username = ref("");
  const password = ref("");
  const error = ref("");

  onMounted(() => {
    if (authStore.isAuthenticate) {
      navigateTo("/logined");
    }
  });

  async function login() {
    error.value = "";
    const result = await authStore.login(username.value, password.value);
    if (result) {
      const { redirectUri } = useRoute().query;
      navigateTo(
        typeof redirectUri === "string" && redirectUri
          ? redirectUri
          : "/logined"
      );
    } else {
      error.value = "login failed: username or password is invalid";
      username.value = "";
      password.value = "";
    }
  }
</script>
