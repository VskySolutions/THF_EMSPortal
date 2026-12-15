<template>
  <!-- The starting spinner of index.html, kept until the first screen's script has arrived. -->
  <div v-if="!firstScreenReady" class="loader" />
  <router-view />
  <session-expiry-warning />
</template>

<script setup>
import { ref, onMounted } from "vue";
import { useRouter } from "vue-router";
import { useAuthStore } from "stores/auth";
import SessionExpiryWarning from "shared/session_expiry_warning.vue";

const authStore = useAuthStore();

const firstScreenReady = ref(false);
useRouter().isReady().catch(() => {}).finally(() => { firstScreenReady.value = true; });

onMounted(() => {
  // Restore the session (load profile + tenants) if a token is present.
  authStore.initialize();
});
</script>
