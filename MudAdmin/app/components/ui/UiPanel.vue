<script setup lang="ts">
withDefaults(defineProps<{
  title?: string
  collapsible?: boolean
}>(), {
  collapsible: false,
})

const open = ref(true)
</script>

<template>
  <fieldset class="mb-2">
    <legend v-if="title && collapsible">
      <button type="button" class="btn-flat flex items-center" @click="open = !open">
        <span class="tree-box" :class="{ 'is-open': open }" />{{ title }}
      </button>
    </legend>
    <legend v-else-if="title">{{ title }}</legend>
    <div v-show="open" class="flex items-start gap-2">
      <div class="flex-1 min-w-0">
        <slot />
      </div>
      <div v-if="$slots.actions" class="shrink-0">
        <slot name="actions" />
      </div>
    </div>
  </fieldset>
</template>
