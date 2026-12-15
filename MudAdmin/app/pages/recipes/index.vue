<script setup lang="ts">
definePageMeta({ layout: 'admin' })
await navigateTo('/entities/recipe', { replace: true })
</script>

<template>
  <div class="">Recipes moved to <NuxtLink to="/entities/recipe" class="text-link hover:underline">/entities/recipe</NuxtLink></div>
</template>
