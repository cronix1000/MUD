<script setup lang="ts">
export interface UiTabItem {
  key: string
  label: string
}

defineProps<{
  tabs: UiTabItem[]
  modelValue: string
}>()

const emit = defineEmits<{ 'update:modelValue': [string] }>()
</script>

<template>
  <div class="tabs" role="tablist">
    <button
      v-for="t in tabs"
      :key="t.key"
      type="button"
      role="tab"
      class="tab"
      :class="modelValue === t.key ? 'is-active' : ''"
      :aria-selected="modelValue === t.key"
      @click="emit('update:modelValue', t.key)"
    >
      {{ t.label }}
    </button>
  </div>
</template>
