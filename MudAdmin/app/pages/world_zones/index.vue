<script setup lang="ts">
definePageMeta({ layout: 'admin' })
await navigateTo('/entities/zone', { replace: true })
</script>

<template>
  <div class="">Zones moved to <NuxtLink to="/entities/zone" class="text-link hover:underline">/entities/zone</NuxtLink></div>
</template>
