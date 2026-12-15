<script setup lang="ts">
definePageMeta({ layout: 'admin' })
await navigateTo('/entities/loot_table', { replace: true })
</script>

<template>
  <div class="">Loot tables moved to <NuxtLink to="/entities/loot_table" class="text-link hover:underline">/entities/loot_table</NuxtLink></div>
</template>
