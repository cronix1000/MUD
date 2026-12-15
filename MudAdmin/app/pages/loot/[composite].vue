<script setup lang="ts">
definePageMeta({ layout: 'admin' })
const route = useRoute()
const tableId = decodeURIComponent(String(route.params.composite))
await navigateTo(`/entities/loot_table/${encodeURIComponent(tableId)}`, { replace: true })
</script>

<template>
  <div class="">Loot table moved to <NuxtLink :to="`/entities/loot_table/${encodeURIComponent(tableId)}`" class="text-link hover:underline">/entities/loot_table/{{ tableId }}</NuxtLink></div>
</template>
