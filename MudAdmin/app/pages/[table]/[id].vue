<script setup lang="ts">
import { encodeCompositeKey, isCompositeKey } from '~/utils/composite-key'
import type { ColumnInfo } from '~/utils/column-info'

definePageMeta({ layout: 'admin' })

const route = useRoute()
const toast = useToast()
const table = computed(() => {
  const p = route.params.table
  return Array.isArray(p) ? p[0] : String(p)
})
const idRaw = computed(() => {
  const p = route.params.id
  return Array.isArray(p) ? p.join('/') : String(p)
})

const { data, refresh, error: loadError } = await useFetch<{ columns: ColumnInfo[]; row: Record<string, unknown> }>(
  () => `/api/tables/${table.value}/${encodeURIComponent(idRaw.value)}`,
)

const composite = computed(() => isCompositeKey(table.value))
const loadMessage = computed(() => (loadError.value as { data?: { statusMessage?: string } } | null)?.data?.statusMessage ?? `Could not load ${table.value}.`)
const row = computed(() => data.value?.row)

function isJsonColumn(c: ColumnInfo): boolean {
  const t = (c.type || '').toLowerCase()
  return c.name.endsWith('_json') || t === 'json' || t === 'jsonb'
}

function toText(v: unknown): string {
  if (v === null || v === undefined) return ''
  return typeof v === 'object' ? JSON.stringify(v, null, 2) : String(v)
}

const original = ref<Record<string, string>>({})
const draft = ref<Record<string, string>>({})

function loadFrom(r: Record<string, unknown>) {
  const next: Record<string, string> = {}
  for (const c of data.value?.columns ?? []) next[c.name] = toText(r[c.name])
  original.value = next
  draft.value = { ...next }
}

watch(() => JSON.stringify(row.value), () => { if (row.value) loadFrom(row.value) }, { immediate: true })

const editable = computed(() => (data.value?.columns ?? []).filter((c) => c.pk !== 1))
const changed = computed(() => editable.value.filter((c) => draft.value[c.name] !== original.value[c.name]))
const dirty = computed(() => changed.value.length > 0)

const jsonErrors = computed(() => changed.value
  .filter((c) => isJsonColumn(c))
  .filter((c) => {
    const raw = (draft.value[c.name] ?? '').trim()
    if (!raw) return false
    try {
      JSON.parse(raw)
      return false
    } catch {
      return true
    }
  })
  .map((c) => c.name))

useDirtyGuard(dirty)
useStatusText(() => (dirty.value ? 'Modified' : ''))

const saving = ref(false)
const error = ref<string | null>(null)

async function save() {
  if (!row.value || !dirty.value || saving.value) return
  if (jsonErrors.value.length) {
    toast.error(`Not valid JSON: ${jsonErrors.value.join(', ')}`)
    return
  }
  const body: Record<string, unknown> = {}
  for (const c of changed.value) {
    const raw = draft.value[c.name] ?? ''
    body[c.name] = raw === '' && c.notnull === 0 ? null : raw
  }
  saving.value = true
  error.value = null
  try {
    const urlKey = composite.value ? encodeCompositeKey(table.value, row.value) : idRaw.value
    await $fetch(`/api/tables/${table.value}/${encodeURIComponent(urlKey)}`, { method: 'PUT', body })
    toast.success('Saved')
    await refresh()
  } catch (e: unknown) {
    const err = e as { data?: { statusMessage?: string }; statusMessage?: string }
    error.value = err?.data?.statusMessage ?? err?.statusMessage ?? 'Save failed'
    toast.error(error.value)
  } finally {
    saving.value = false
  }
}

function rowsFor(c: ColumnInfo): number {
  if (!isJsonColumn(c)) return 1
  return Math.min(14, Math.max(3, (draft.value[c.name] ?? '').split('\n').length))
}
</script>

<template>
  <AdminRoomEditor v-if="composite && table === 'world_rooms'" :entity-id="idRaw" @close="navigateTo('/entities/room')" />
  <div v-else class="space-y-2">
    <div class="toolbar">
      <UiButton size="sm" @click="navigateTo(`/${table}`)">◄ Back</UiButton>
      <span class="divider" />
      <span class="font-bold font-mono">{{ table }}</span>
      <span class="font-mono text-dim">{{ idRaw }}</span>
      <span v-if="dirty" class="badge">Modified</span>
      <span class="flex-1"></span>
      <UiButton size="sm" :disabled="!dirty || saving" @click="row && loadFrom(row)">Revert</UiButton>
      <UiButton size="sm" variant="primary" :disabled="!dirty || saving" @click="save">{{ saving ? 'Saving…' : 'Save' }}</UiButton>
    </div>

    <p v-if="loadError" class="notice notice-error">{{ loadMessage }}</p>
    <p v-else-if="!row" class="notice notice-error">Row not found.</p>

    <form v-else class="space-y-2" @submit.prevent="save">
      <UiPanel :title="`${table} row`">
        <div class="w-full space-y-2">
          <div
            v-for="c in data?.columns"
            :key="c.name"
            class="grid grid-cols-[minmax(120px,200px)_1fr] md:grid-cols-[200px_minmax(0,560px)] gap-3 items-start"
          >
            <label class="font-mono pt-1" :for="`col-${c.name}`">
              {{ c.name }}
              <span class="text-dim">({{ c.type }})</span>
              <span v-if="c.pk === 1" class="text-navy ml-1">[key]</span>
            </label>
            <textarea
              :id="`col-${c.name}`"
              v-model="draft[c.name]"
              :rows="rowsFor(c)"
              :disabled="c.pk === 1"
              spellcheck="false"
              class="w-full font-mono"
              :class="jsonErrors.includes(c.name) ? 'is-invalid' : ''"
            ></textarea>
          </div>
        </div>
      </UiPanel>
      <p v-if="error" class="notice notice-error">{{ error }}</p>
      <p class="text-dim">Only the fields you change are saved. JSON fields must stay valid JSON; clear one to store null.</p>
    </form>
  </div>
</template>
