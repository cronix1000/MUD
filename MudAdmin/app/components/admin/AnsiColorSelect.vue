<script setup lang="ts">
import { ANSI_COLORS, ANSI_BG_COLORS, ansiToCss, ansiBgToCss } from '~/utils/ansi'

const props = withDefaults(defineProps<{
  modelValue: string
  background?: boolean
}>(), {
  background: false,
})

const emit = defineEmits<{ 'update:modelValue': [string] }>()

const colors = computed(() => (props.background ? ANSI_BG_COLORS : ANSI_COLORS))

const swatchText = computed(() => (props.background ? '  ' : 'A'))

const swatchStyle = computed(() => {
  if (props.background) {
    return { backgroundColor: ansiBgToCss(props.modelValue) ?? '#1a1a1a' }
  }
  return { color: ansiToCss(props.modelValue), backgroundColor: '#1a1a1a' }
})

const customValue = computed(() => {
  if (!props.modelValue) return ''
  return colors.value.some((c) => c.code === props.modelValue) ? '' : props.modelValue
})
</script>

<template>
  <div class="flex items-center gap-2">
    <select
      :value="colors.some((c) => c.code === modelValue) ? modelValue : ''"
      class="flex-1 font-mono"
      @change="emit('update:modelValue', ($event.target as HTMLSelectElement).value)"
    >
      <option v-if="background" value="">— none —</option>
      <option v-if="customValue" value="">{{ customValue }} (custom)</option>
      <option v-for="c in colors" :key="c.code" :value="c.code">{{ c.code }} {{ c.label }}</option>
    </select>
    <span
      class="w-7 h-7 inline-flex items-center justify-center font-mono border border-shadow flex-shrink-0"
      :style="swatchStyle"
    >{{ swatchText }}</span>
  </div>
</template>
