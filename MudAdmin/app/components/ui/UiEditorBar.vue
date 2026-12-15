<script setup lang="ts">
withDefaults(defineProps<{
  title: string
  subtitle?: string
  dirty?: boolean
  saving?: boolean
  saveLabel?: string
}>(), {
  subtitle: '',
  dirty: false,
  saving: false,
  saveLabel: 'Save',
})

const emit = defineEmits<{ back: []; save: [] }>()

function onKey(e: KeyboardEvent) {
  if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') {
    e.preventDefault()
    emit('save')
  }
}

onMounted(() => window.addEventListener('keydown', onKey))
onBeforeUnmount(() => window.removeEventListener('keydown', onKey))
</script>

<template>
  <div class="toolbar toolbar-sticky">
    <button type="button" class="btn-compact" @click="emit('back')">◄ Back</button>
    <span class="divider" />
    <div class="flex items-baseline gap-2 min-w-0">
      <span class="font-bold font-mono truncate">{{ title }}</span>
      <span v-if="subtitle" class="font-mono text-dim truncate">{{ subtitle }}</span>
    </div>
    <span v-if="dirty" class="badge">Modified</span>
    <div class="ml-auto flex items-center gap-2 shrink-0">
      <slot name="actions" />
      <button type="button" class="btn-primary" :disabled="saving" @click="emit('save')">
        {{ saving ? 'Saving…' : saveLabel }}
      </button>
    </div>
  </div>
</template>
