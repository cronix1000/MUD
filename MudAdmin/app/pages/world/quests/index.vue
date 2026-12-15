<script setup lang="ts">
definePageMeta({ layout: 'admin' })
await navigateTo('/entities/quest', { replace: true })
</script>

<template>
  <div class="">Quests moved to <NuxtLink to="/entities/quest" class="text-link hover:underline">/entities/quest</NuxtLink></div>
</template>
