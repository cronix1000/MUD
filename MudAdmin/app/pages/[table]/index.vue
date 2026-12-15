<script setup lang="ts">
import { encodeCompositeKey, isCompositeKey } from '~/utils/composite-key'
import type { ColumnInfo } from '~/utils/column-info'
import type { ConfirmOptions } from '~/components/ui/UiConfirmDialog.vue'
import InspectDrawer from '~/components/admin/InspectDrawer.vue'

definePageMeta({ layout: 'admin' })

const route = useRoute()
const toast = useToast()
const table = computed(() => String(route.params.table))

function isAutoManagedColumn(col: ColumnInfo): boolean {
  return col.is_identity === 1
}

const PAGE_SIZE = 24

interface CardSchema {
  primary: string
  secondary: string[]
  hidden: string[]
  pk?: string
}

function detectSchema(cols: ColumnInfo[]): CardSchema {
  const names = cols.map((c) => c.name)
  const primary =
    names.find((n) => n === 'name') ??
    names.find((n) => n === 'title') ??
    names.find((n) => n === 'quest_id') ??
    names.find((n) => n === 'recipe_id') ??
    names.find((n) => n === 'template_id') ??
    names.find((n) => n === 'skill_id') ??
    names.find((n) => n === 'node_id') ??
    names.find((n) => n === 'category_id') ??
    names.find((n) => n === 'id') ??
    names[0] ?? ''
  const skip = new Set([primary, 'description', 'script_ref', 'extra_json', 'components_json', 'attack_patterns_json', 'dialogue_root', 'spawn_x', 'spawn_y', 'to_room_id', 'dest_x', 'dest_y', 'portal_name', 'auto_trigger', 'is_portal', 'is_one_way', 'dest_room', 'icon', 'src_room', 'color', 'char', 'block_type', 'pattern', 'layout_json'])
  const secondary = names.filter((n) => !skip.has(n) && n !== primary).slice(0, 4)
  const hidden = names.filter((n) => n !== primary && !secondary.includes(n) && /_json$/.test(n))
  const pk = cols.find((c) => c.pk === 1)?.name
  return { primary, secondary, hidden, pk: pk ?? undefined }
}

const search = ref('')
const offset = ref(0)
const view = ref<'cards' | 'table'>('table')

interface TableList {
  columns: ColumnInfo[]
  rows: Record<string, unknown>[]
  limit: number
  offset: number
  total: number
}

const { data, refresh, pending, error: loadError } = await useFetch<TableList>(
  () => {
    const q = search.value.trim()
    const params = new URLSearchParams()
    if (q) params.set('q', q)
    params.set('offset', String(offset.value))
    params.set('limit', String(PAGE_SIZE))
    return `/api/tables/${table.value}?${params.toString()}`
  },
  { watch: [search, offset] },
)

useStatusText(() => (data.value ? `${data.value.total} row(s) in ${table.value}` : 'Loading…'))

const composite = computed(() => isCompositeKey(table.value))

const loadMessage = computed(() => (loadError.value as { data?: { statusMessage?: string } } | null)?.data?.statusMessage ?? `Could not load ${table.value}.`)
const pkColumns = computed(() => (data.value?.columns ?? []).filter((c) => c.pk === 1))
const canEdit = computed(() => composite.value || pkColumns.value.length === 1)
const total = computed(() => data.value?.total ?? 0)

const schema = computed<CardSchema>(() => {
  const cols = data.value?.columns ?? []
  return detectSchema(cols)
})

function rowKey(row: Record<string, unknown>): string {
  if (composite.value) return encodeURIComponent(encodeCompositeKey(table.value, row))
  const pk = pkColumns.value[0]?.name
  return encodeURIComponent(pk ? String(row[pk]) : JSON.stringify(row))
}

function rowHref(row: Record<string, unknown>): string {
  return `/${table.value}/${rowKey(row)}`
}

const hasMore = computed(() => offset.value + (data.value?.rows.length ?? 0) < total.value)
const hasPrev = computed(() => offset.value > 0)

const showCreate = ref(false)
const createBody = ref<Record<string, unknown>>({})
const createRefs = ref<Record<string, Record<string, unknown>[]>>({})

function openCreate() {
  if (table.value === 'world_interactables') {
    navigateTo('/world_interactables/new')
    return
  }
  createBody.value = {}
  createRefs.value = {}
  errorMessage.value = null
  showCreate.value = true
  void loadCreateRefs()
}

async function loadCreateRefs() {
  const cols = data.value?.columns ?? []
  const next: Record<string, Record<string, unknown>[]> = { ...createRefs.value }
  for (const c of cols) {
    if (isAutoManagedColumn(c)) continue
    if (!c.fk) continue
    try {
      const params = new URLSearchParams()
      params.set('limit', '200')
      const res = await $fetch<{ rows: Record<string, unknown>[] }>(`/api/tables/${c.fk.table}?${params.toString()}`)
      next[c.name] = res.rows ?? []
    } catch {
      next[c.name] = []
    }
  }
  createRefs.value = next
}

const createMissing = computed<ColumnInfo[]>(() => {
  const cols = data.value?.columns ?? []
  return cols.filter((c) => {
    if (isAutoManagedColumn(c)) return false
    const v = createBody.value[c.name]
    if (v !== undefined && v !== null && String(v).length > 0) return false
    if (c.notnull === 0) return false
    if (c.dflt_value !== null) return false
    return true
  })
})

const createBlocked = computed(() => createMissing.value.length > 0)
const errorMessage = ref<string | null>(null)

async function createRow() {
  if (createBlocked.value) return
  try {
    await $fetch(`/api/tables/${table.value}`, { method: 'POST', body: createBody.value })
    showCreate.value = false
    offset.value = 0
    toast.success('Row created')
    await refresh()
  } catch (e: unknown) {
    const err = e as { data?: { statusMessage?: string } }
    errorMessage.value = err.data?.statusMessage ?? 'Create failed'
  }
}

const confirmRef = ref<{ ask: (opts: ConfirmOptions) => Promise<boolean> } | null>(null)

async function deleteRow(row: Record<string, unknown>) {
  const ok = await confirmRef.value?.ask({
    title: 'Delete row',
    body: `Delete this row from ${table.value}?\n\nThis cannot be undone.`,
    confirmLabel: 'Delete',
    danger: true,
  })
  if (!ok) return
  try {
    await $fetch(`/api/tables/${table.value}/${rowKey(row)}`, { method: 'DELETE' })
    if (selectedRow.value === row) selectedRow.value = null
    toast.success('Row deleted')
    await refresh()
  } catch (e: unknown) {
    const err = e as { data?: { statusMessage?: string } }
    toast.error(err.data?.statusMessage ?? 'Delete failed')
  }
}

const selectedRow = ref<Record<string, unknown> | null>(null)
const drawerOpen = computed(() => selectedRow.value !== null)

function openRow(row: Record<string, unknown>) {
  selectedRow.value = row
}

const selectedKeys = ref<Set<string>>(new Set())

function toggleSelect(key: string) {
  if (selectedKeys.value.has(key)) selectedKeys.value.delete(key)
  else selectedKeys.value.add(key)
}

function toggleAll(checked: boolean) {
  selectedKeys.value.clear()
  if (checked) for (const r of data.value?.rows ?? []) selectedKeys.value.add(rowKey(r))
}

async function bulkDelete() {
  const keys = [...selectedKeys.value]
  if (!keys.length) return
  const ok = await confirmRef.value?.ask({
    title: 'Delete rows',
    body: `Delete ${keys.length} selected row(s) from ${table.value}?\n\nThis cannot be undone.`,
    confirmLabel: 'Delete',
    danger: true,
  })
  if (!ok) return
  let failed = 0
  for (const k of keys) {
    try {
      await $fetch(`/api/tables/${table.value}/${k}`, { method: 'DELETE' })
    } catch {
      failed++
    }
  }
  selectedKeys.value.clear()
  await refresh()
  if (failed) toast.error(`${failed} row(s) could not be deleted`)
  else toast.success(`${keys.length} row(s) deleted`)
}

function formatValue(v: unknown, col?: ColumnInfo): string {
  if (v === null || v === undefined) return '—'
  if (typeof v === 'object') return JSON.stringify(v)
  if (typeof v === 'string' && v.length > 80 && (!col || !col.name.endsWith('_json'))) {
    return v.slice(0, 80) + '…'
  }
  return String(v)
}

function displayValue(row: Record<string, unknown>, name: string): string {
  const v = row[name]
  if (v === null || v === undefined) return ''
  if (typeof v === 'string') return v
  return JSON.stringify(v, null, 2)
}
</script>

<template>
  <div class="space-y-2">
    <div class="toolbar">
      <span class="font-bold font-mono">{{ table }}</span>
      <span class="text-dim">{{ total }} row(s){{ search ? ' match' : '' }}</span>
      <span class="flex-1"></span>
      <input v-model="search" placeholder="Search…" class="w-52" />
      <div class="flex">
        <button type="button" class="btn-compact" :class="view === 'cards' ? 'is-toggled' : ''" @click="view = 'cards'">Cards</button>
        <button type="button" class="btn-compact" :class="view === 'table' ? 'is-toggled' : ''" @click="view = 'table'">Table</button>
      </div>
      <UiButton v-if="selectedKeys.size" size="sm" variant="danger" @click="bulkDelete">Delete {{ selectedKeys.size }} selected</UiButton>
      <UiButton v-if="canEdit" size="sm" variant="primary" @click="openCreate">New row</UiButton>
    </div>

    <p v-if="errorMessage && !showCreate" class="notice notice-error">{{ errorMessage }}</p>
    <p v-if="loadError" class="notice notice-error">{{ loadMessage }}</p>
    <p v-if="data && !canEdit" class="notice notice-warn">
      {{ table }} has no single-column primary key, so its rows are listed read-only.
    </p>

    <div v-if="pending && !data" class="text-dim">Loading…</div>

    <div v-else-if="!data?.rows.length" class="panel p-6 text-center space-y-2">
      <p>No rows {{ search ? 'match your search' : 'yet' }}.</p>
      <UiButton v-if="canEdit" variant="primary" @click="openCreate">Add the first row</UiButton>
    </div>

    <template v-else>
      <div v-if="view === 'cards'" class="grid grid-cols-1 md:grid-cols-2 xl:grid-cols-3 gap-2">
        <div
          v-for="row in data.rows"
          :key="rowKey(row)"
          class="raised p-2 cursor-pointer"
          :class="selectedKeys.has(rowKey(row)) ? 'outline outline-2 outline-navy' : ''"
          @click="openRow(row)"
        >
          <div class="flex items-start justify-between gap-2 mb-1">
            <div class="font-mono font-bold text-navy truncate flex-1">{{ String(row[schema.primary] ?? '') }}</div>
            <input
              v-if="canEdit"
              type="checkbox"
              :checked="selectedKeys.has(rowKey(row))"
              aria-label="Select row"
              @click.stop="toggleSelect(rowKey(row))"
            />
          </div>
          <div class="space-y-0.5">
            <div v-for="sec in schema.secondary" :key="sec" class="flex items-baseline gap-2">
              <span class="text-dim font-mono w-24 shrink-0 truncate">{{ sec }}</span>
              <span class="truncate font-mono" :title="displayValue(row, sec)">{{ formatValue(row[sec]) }}</span>
            </div>
          </div>
          <div v-if="canEdit" class="mt-1 text-link">Open</div>
        </div>
      </div>

      <div v-else class="listview-box">
        <table class="listview">
          <thead>
            <tr>
              <th v-if="canEdit" class="w-8">
                <input type="checkbox" aria-label="Select all rows" :checked="selectedKeys.size > 0 && selectedKeys.size >= data.rows.length" @change="toggleAll(($event.target as HTMLInputElement).checked)" />
              </th>
              <th v-for="c in data?.columns" :key="c.name">{{ c.name }}</th>
            </tr>
          </thead>
          <tbody>
            <tr
              v-for="row in data.rows"
              :key="rowKey(row)"
              class="cursor-pointer"
              :class="selectedKeys.has(rowKey(row)) ? 'is-selected' : ''"
              @click="openRow(row)"
            >
              <td v-if="canEdit" @click.stop>
                <input
                  type="checkbox"
                  aria-label="Select row"
                  :checked="selectedKeys.has(rowKey(row))"
                  @change="toggleSelect(rowKey(row))"
                />
              </td>
              <td v-for="c in data?.columns" :key="c.name" class="font-mono whitespace-nowrap" :title="displayValue(row, c.name)">
                {{ formatValue(row[c.name], c) }}
              </td>
            </tr>
          </tbody>
        </table>
      </div>

      <div v-if="hasPrev || hasMore" class="toolbar">
        <span class="text-dim">Rows {{ offset + 1 }}–{{ offset + data.rows.length }} of {{ total }}</span>
        <span class="flex-1"></span>
        <UiButton size="sm" :disabled="!hasPrev" @click="offset = Math.max(0, offset - PAGE_SIZE)">◄ Previous</UiButton>
        <UiButton size="sm" :disabled="!hasMore" @click="offset += PAGE_SIZE">Next ►</UiButton>
      </div>
    </template>

    <InspectDrawer
      v-if="drawerOpen && selectedRow"
      :row="selectedRow"
      :columns="data?.columns ?? []"
      :table="table"
      :row-key="rowKey(selectedRow)"
      :edit-href="canEdit ? rowHref(selectedRow) : ''"
      :can-delete="canEdit"
      @close="selectedRow = null"
      @delete="deleteRow"
    />

    <UiDialog v-if="showCreate" :title="`New row in ${table}`" width="640px" @close="showCreate = false">
      <form class="dialog-body space-y-2" @submit.prevent="createRow">
        <p v-if="errorMessage" class="notice notice-error">{{ errorMessage }}</p>
        <p v-if="createMissing.length" class="notice notice-warn">Still needed: {{ createMissing.map((c) => c.name).join(', ') }}</p>
        <div v-for="c in data?.columns" :key="c.name" class="grid grid-cols-[160px_1fr] gap-2 items-center">
          <label class="font-mono" :for="`new-${c.name}`">
            {{ c.name }}
            <span class="text-dim">({{ c.type }})</span>
          </label>
          <p v-if="isAutoManagedColumn(c)" class="text-dim">assigned automatically</p>
          <select v-else-if="c.fk" :id="`new-${c.name}`" v-model="createBody[c.name]">
            <option value="">— pick —</option>
            <option
              v-for="r in (createRefs[c.name] ?? [])"
              :key="String(r[c.fk.column])"
              :value="String(r[c.fk.column])"
            >{{ String(r[c.fk.column]) }}</option>
          </select>
          <textarea
            v-else
            :id="`new-${c.name}`"
            v-model="createBody[c.name]"
            :rows="c.name.endsWith('_json') ? 4 : 1"
            spellcheck="false"
            class="font-mono"
            :placeholder="c.dflt_value !== null ? String(c.dflt_value) : (c.notnull === 1 ? 'required' : '')"
          ></textarea>
        </div>
        <div class="dialog-actions">
          <UiButton size="sm" @click="showCreate = false">Cancel</UiButton>
          <UiButton size="sm" variant="primary" type="submit" :disabled="createBlocked">Create</UiButton>
        </div>
      </form>
    </UiDialog>

    <UiConfirmDialog ref="confirmRef" />
  </div>
</template>
