<script setup lang="ts">
import type { ColumnInfo } from '~/utils/column-info'

const props = withDefaults(defineProps<{
  row: Record<string, unknown>
  columns: ColumnInfo[]
  table: string
  rowKey: string
  editHref: string
  canDelete?: boolean
}>(), {
  canDelete: true,
})

const emit = defineEmits<{
  close: []
  delete: [row: Record<string, unknown>]
}>()

function isJsonColumn(name: string): boolean {
  return name.endsWith('_json')
}

function asJson(v: unknown): string | null {
  if (typeof v === 'object' && v !== null) return JSON.stringify(v, null, 2)
  if (typeof v !== 'string') return null
  try {
    return JSON.stringify(JSON.parse(v), null, 2)
  } catch {
    return null
  }
}

function displayValue(v: unknown): string {
  if (v === null || v === undefined) return ''
  return typeof v === 'object' ? JSON.stringify(v, null, 2) : String(v)
}

function copyValue(value: unknown) {
  navigator.clipboard?.writeText(displayValue(value)).catch(() => {})
}

function copyKey() {
  navigator.clipboard?.writeText(props.rowKey).catch(() => {})
}
</script>

<template>
  <div class="overlay drawer-host" @click.self="emit('close')">
    <div class="win drawer" role="dialog" aria-modal="true" :aria-label="`${table} row`">
      <div class="win-title">
        <UiIcon name="grid" :size="16" />
        <span>{{ table }}</span>
        <button type="button" class="win-close" aria-label="Close" @click="emit('close')">
          <UiIcon name="close" :size="8" />
        </button>
      </div>
      <div class="toolbar drawer-bar">
        <span class="font-mono truncate">{{ rowKey || '—' }}</span>
        <UiButton size="sm" @click="copyKey">Copy key</UiButton>
        <span class="flex-1"></span>
        <NuxtLink v-if="editHref" :to="editHref" class="btn btn-primary">Edit</NuxtLink>
        <UiButton v-if="canDelete" size="sm" variant="danger" @click="emit('delete', row)">Delete</UiButton>
      </div>
      <div class="flex-1 overflow-auto p-2 space-y-2">
        <fieldset v-for="c in columns" :key="c.name" class="mb-0">
          <legend class="font-mono">
            {{ c.name }}
            <span class="text-dim">({{ c.type }})</span>
            <span v-if="c.pk === 1" class="text-navy">key</span>
          </legend>
          <div class="flex items-start gap-2">
            <div class="flex-1 min-w-0">
              <pre v-if="isJsonColumn(c.name) || typeof row[c.name] === 'object'" class="term p-2 overflow-auto max-h-48 whitespace-pre">{{ asJson(row[c.name]) ?? displayValue(row[c.name]) }}</pre>
              <div v-else class="font-mono break-all">{{ displayValue(row[c.name]) || '—' }}</div>
            </div>
            <button type="button" class="btn-link shrink-0" @click="copyValue(row[c.name])">Copy</button>
          </div>
        </fieldset>
      </div>
    </div>
  </div>
</template>

<style scoped>
.drawer-host {
  justify-content: flex-end;
  align-items: stretch;
  background: rgba(0, 0, 0, 0.2);
}
.drawer {
  display: flex;
  flex-direction: column;
  width: 480px;
  max-width: 100%;
  height: 100%;
}
.drawer-bar {
  padding: 4px 2px;
  border-bottom: 1px solid var(--shadow);
}
</style>
