<script setup lang="ts">
definePageMeta({ layout: 'admin' })
await navigateTo('/entities/item', { replace: true })
</script>

<template>
  <div class="">Items moved to <NuxtLink to="/entities/item" class="text-link hover:underline">/entities/item</NuxtLink></div>
</template>
