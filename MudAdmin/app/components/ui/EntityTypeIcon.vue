<script setup lang="ts">
import { ENTITY_ICONS, ENTITY_PAINT, isWikiEntityType } from '~/utils/wikiParser'

const props = withDefaults(defineProps<{
  type: string
  size?: number
}>(), {
  size: 16,
})

const kind = computed(() => (isWikiEntityType(props.type) ? props.type : 'item'))
const color = computed(() => ENTITY_PAINT[kind.value])
const onLight = computed(() => {
  const m = /^#(..)(..)(..)$/.exec(color.value)
  if (!m) return false
  const [r, g, b] = [m[1]!, m[2]!, m[3]!].map((x) => parseInt(x, 16))
  return (r! * 299 + g! * 587 + b! * 114) / 1000 > 150
})
</script>

<template>
  <span
    class="chip"
    :style="[
      { background: color, width: `${size}px`, height: `${size}px`, fontSize: `${Math.round(size * 0.6)}px` },
      onLight
        ? { color: '#000000', textShadow: '1px 1px 0 rgba(255,255,255,.6)' }
        : {},
    ]"
    :title="kind"
  >{{ ENTITY_ICONS[kind] }}</span>
</template>
