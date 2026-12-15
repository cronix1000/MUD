<script setup lang="ts">
definePageMeta({ layout: 'admin' })
const route = useRoute()
const id = computed(() => Array.isArray(route.params.id) ? route.params.id.join('/') : String(route.params.id))
await navigateTo(`/entities/interactable/${id.value}`, { replace: true })
</script>

<template>
  <div class="">Interactable editor moved to <NuxtLink :to="`/entities/interactable/${id}`" class="text-link hover:underline">/entities/interactable/{{ id }}</NuxtLink></div>
</template>
