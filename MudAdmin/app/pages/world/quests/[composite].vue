<script setup lang="ts">
definePageMeta({ layout: 'admin' })
const route = useRoute()
const questId = decodeURIComponent(String(route.params.composite))
await navigateTo(`/entities/quest/${encodeURIComponent(questId)}`, { replace: true })
</script>

<template>
  <div class="">Quest moved to <NuxtLink :to="`/entities/quest/${encodeURIComponent(questId)}`" class="text-link hover:underline">/entities/quest/{{ questId }}</NuxtLink></div>
</template>
