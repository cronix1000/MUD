<script setup lang="ts">
const { toasts, dismiss } = useToast()

const iconFor = (kind: string) => (kind === 'error' ? 'error' : 'info')
</script>

<template>
  <div class="fixed bottom-9 right-2 z-[110] flex flex-col gap-2 w-80 max-w-[calc(100vw-16px)]">
    <div v-for="t in toasts" :key="t.id" class="win" role="status">
      <div class="win-title">
        <UiIcon name="computer" :size="16" />
        <span>MudAdmin</span>
        <button type="button" class="win-close" aria-label="Dismiss" @click="dismiss(t.id)">
          <UiIcon name="close" :size="8" />
        </button>
      </div>
      <div class="dialog-body">
        <UiIcon :name="iconFor(t.kind)" :size="32" />
        <span class="min-w-0 break-words">{{ t.message }}</span>
      </div>
    </div>
  </div>
</template>
