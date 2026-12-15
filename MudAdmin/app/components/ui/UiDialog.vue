<script setup lang="ts">
const props = withDefaults(defineProps<{
  title: string
  width?: string
  icon?: string
  closable?: boolean
}>(), {
  width: '440px',
  icon: 'computer',
  closable: true,
})

const emit = defineEmits<{ close: [] }>()

function close() {
  if (props.closable) emit('close')
}

function onKey(e: KeyboardEvent) {
  if (e.key === 'Escape') close()
}

const dialogRef = ref<HTMLDivElement | null>(null)

onMounted(() => {
  window.addEventListener('keydown', onKey)
  const first = dialogRef.value?.querySelector<HTMLElement>('input, select, textarea, button')
  first?.focus()
})

onBeforeUnmount(() => {
  window.removeEventListener('keydown', onKey)
})
</script>

<template>
  <Teleport to="body">
    <div class="overlay" @click.self="close">
      <div ref="dialogRef" class="win dialog" :style="{ width }" role="dialog" aria-modal="true" :aria-label="title">
        <div class="win-title">
          <UiIcon :name="icon" :size="16" />
          <span>{{ title }}</span>
          <button v-if="closable" type="button" class="win-close" aria-label="Close" @click="close">
            <UiIcon name="close" :size="8" />
          </button>
        </div>
        <slot />
      </div>
    </div>
  </Teleport>
</template>
