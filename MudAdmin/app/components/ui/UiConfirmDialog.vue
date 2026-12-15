<script setup lang="ts">
export interface ConfirmOptions {
  title: string
  body?: string
  confirmLabel?: string
  cancelLabel?: string
  danger?: boolean
}

const visible = ref(false)
const options = ref<ConfirmOptions>({ title: '' })
const confirmRef = ref<HTMLButtonElement | null>(null)
let resolver: ((ok: boolean) => void) | null = null

function ask(opts: ConfirmOptions): Promise<boolean> {
  options.value = opts
  visible.value = true
  nextTick(() => confirmRef.value?.focus())
  return new Promise((resolve) => {
    resolver = resolve
  })
}

function settle(ok: boolean) {
  visible.value = false
  resolver?.(ok)
  resolver = null
}

onBeforeUnmount(() => settle(false))

defineExpose({ ask })
</script>

<template>
  <Teleport to="body">
    <div v-if="visible" class="overlay" @keydown.escape="settle(false)">
      <div class="win dialog" role="dialog" aria-modal="true" :aria-label="options.title">
        <div class="win-title">
          <UiIcon name="computer" :size="16" />
          <span>{{ options.title }}</span>
          <button type="button" class="win-close" aria-label="Close" @click="settle(false)">
            <UiIcon name="close" :size="8" />
          </button>
        </div>
        <div class="dialog-body dialog-body-centered">
          <UiIcon :name="options.danger ? 'warning' : 'question'" :size="32" />
          <div class="whitespace-pre-line">{{ options.body }}</div>
        </div>
        <div class="dialog-actions">
          <button type="button" @click="settle(false)">{{ options.cancelLabel ?? 'Cancel' }}</button>
          <button
            ref="confirmRef"
            type="button"
            class="btn-primary"
            :class="options.danger ? 'btn-danger' : ''"
            @click="settle(true)"
          >{{ options.confirmLabel ?? 'OK' }}</button>
        </div>
      </div>
    </div>
  </Teleport>
</template>
