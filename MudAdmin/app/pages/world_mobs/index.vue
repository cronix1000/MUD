<script setup lang="ts">
definePageMeta({ layout: 'admin' })
await navigateTo('/entities/mob', { replace: true })
</script>

<template>
  <div class="">Mobs moved to <NuxtLink to="/entities/mob" class="text-link hover:underline">/entities/mob</NuxtLink></div>
</template>
