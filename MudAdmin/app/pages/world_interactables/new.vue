<script setup lang="ts">
definePageMeta({ layout: 'admin' })
await navigateTo('/entities/interactable', { replace: true })
</script>

<template>
  <div class="">Interactable creation moved to <NuxtLink to="/entities/interactable" class="text-link hover:underline">/entities/interactable</NuxtLink></div>
</template>
