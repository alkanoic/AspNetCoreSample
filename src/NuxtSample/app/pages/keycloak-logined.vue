<template>
  <div>
    <label>keycloak-logined</label>
    <p>UserName: {{ keycloakAuthStore.getUsername }}</p>
    <p>FirstName: {{ keycloakAuthStore.getFirstName }}</p>
    <p>LastName: {{ keycloakAuthStore.getLastName }}</p>
    <p>Email: {{ keycloakAuthStore.getEmail }}</p>
    <p>Token: {{ keycloakAuthStore.getToken }}</p>
    <p>RefreshToken: {{ keycloakAuthStore.getRefreshToken }}</p>
    <p>Roles: {{ keycloakAuthStore.getRoles }}</p>
    <p>Expire: {{ keycloakAuthStore.getExpire }}</p>
    <p>Iat: {{ keycloakAuthStore.getIat }}</p>
    <UButton @click="logout">logout</UButton>
    <hr class="my-3" />
    <UButton color="secondary" @click="fetchWebapi">webapi</UButton>
    <p>{{ webapi }}</p>
    <UButton @click="refreshAccessToken">Refresh</UButton>
    <p>{{ refresh }}</p>
  </div>
</template>

<script setup lang="ts">
  import { useKeycloakAuthStore } from "~/store/keycloakAuthStore";

  const keycloakAuthStore = useKeycloakAuthStore();
  const webapi = ref("");
  const refresh = ref();

  definePageMeta({
    middleware: "keycloak-auth",
  });

  async function logout() {
    await keycloakAuthStore.Logout(location.origin);
  }

  async function fetchWebapi() {
    webapi.value = "";
    try {
      const runtimeConfig = useRuntimeConfig();
      const params = {
        sample: "sample",
      };
      const response = await fetch(
        `${runtimeConfig.public.apiBaseUrl}/api/TokenTest/Sample?` +
          new URLSearchParams(params),
        {
          method: "GET",
          headers: {
            accept: "application/json",
            Authorization: `Bearer ${keycloakAuthStore.getToken}`,
          },
        }
      );
      if (response.ok) {
        // /api/TokenTest/Sample は文字列を text/plain で返すため text() で読む
        webapi.value = await response.text();
        return true;
      } else {
        console.log("webapi failed");
        return false;
      }
    } catch (error) {
      console.error(error);
      return false;
    }
  }

  async function refreshAccessToken() {
    await keycloakAuthStore.RefreshAccessToken();
    refresh.value = new Date();
  }
</script>
