<script setup lang="ts">
import type { ConfirmOptions } from '~/components/ui/UiConfirmDialog.vue'
import { tilePreviewStyle } from '~/utils/ansi'

const toast = useToast()
const confirmRef = ref<{ ask: (opts: ConfirmOptions) => Promise<boolean> } | null>(null)

interface TerrainRow {
  entity_id: string
  doc: Record<string, unknown>
  symbol: string
  name: string
  color: string
  bg_color: string
  blocks_move: boolean
  blocks_sight: boolean
  move_cost: number
}

const { data: terrainsData, refresh } = await useFetch<{
  rows: Array<{ entity_id: string; doc: Record<string, unknown> }>
}>('/api/entities/terrain', { query: { limit: 500 } })

const rows = computed<TerrainRow[]>(() =>
  (terrainsData.value?.rows ?? []).map((r) => {
    const d = r.doc
    return {
      entity_id: r.entity_id,
      doc: d,
      symbol: String(d.symbol ?? r.entity_id),
      name: String(d.name ?? ''),
      color: d.color == null ? '' : String(d.color),
      bg_color: d.bg_color == null ? '' : String(d.bg_color),
      blocks_move: d.blocks_move === true,
      blocks_sight: d.blocks_sight === true,
      move_cost: Number(d.move_cost ?? 1),
    }
  }),
)

const newRow = ref({
  symbol: '',
  name: '',
  color: '&y',
  bg_color: '',
  blocks_move: false,
  blocks_sight: false,
  move_cost: 1,
})

const editing = ref<Record<string, Partial<TerrainRow>>>({})

function isSymbolValid(symbol: string): boolean {
  return symbol.length === 1 && symbol.charCodeAt(0) >= 0x21 && symbol.charCodeAt(0) <= 0x7e
}

const invalidSymbols = computed(() =>
  [...new Set(rows.value.filter((r) => !isSymbolValid(r.symbol)).map((r) => r.symbol))],
)
const invalidSymbolList = computed(() => invalidSymbols.value.map((s) => `'${s}'`).join(' '))
const newSymbolInvalid = computed(() => newRow.value.symbol.length > 0 && !isSymbolValid(newRow.value.symbol))

const usedSymbols = computed(() => new Set(rows.value.map((r) => r.symbol)))
const symbolConflict = computed(() => usedSymbols.value.has(newRow.value.symbol))

async function addRow() {
  if (!isSymbolValid(newRow.value.symbol)) {
    toast.error('Use one plain character such as # or ~')
    return
  }
  if (!newRow.value.name) {
    toast.error('Name is required')
    return
  }
  if (symbolConflict.value) {
    toast.error(`symbol '${newRow.value.symbol}' is already in the palette`)
    return
  }
  try {
    await $fetch('/api/entities/terrain', {
      method: 'POST',
      body: {
        id: newRow.value.symbol,
        doc: {
          symbol: newRow.value.symbol,
          name: newRow.value.name,
          color: newRow.value.color,
          bg_color: newRow.value.bg_color,
          blocks_move: newRow.value.blocks_move === true,
          blocks_sight: newRow.value.blocks_sight === true,
          move_cost: Number(newRow.value.move_cost) || 1,
        },
      },
    })
    toast.success(`Created ${newRow.value.symbol}`)
    newRow.value = { ...newRow.value, symbol: '', name: '' }
    await refresh()
  } catch (e: unknown) {
    const err = e as { data?: { statusMessage?: string } }
    toast.error(err.data?.statusMessage ?? 'Create failed')
  }
}

async function saveRow(r: TerrainRow) {
  const patch = editing.value[r.entity_id] ?? {}
  const symbol = String(patch.symbol ?? r.symbol)
  if (!isSymbolValid(symbol)) {
    toast.error('Use one plain character such as # or ~')
    return
  }
  const doc: Record<string, unknown> = {
    ...r.doc,
    symbol,
    name: (patch.name ?? r.name) as string,
    color: (patch.color ?? r.color) as string,
    bg_color: (patch.bg_color ?? r.bg_color) as string,
    blocks_move: (patch.blocks_move ?? r.blocks_move) === true,
    blocks_sight: (patch.blocks_sight ?? r.blocks_sight) === true,
    move_cost: Number(patch.move_cost ?? r.move_cost) || 1,
  }
  try {
    await $fetch(`/api/entities/terrain/${encodeURIComponent(r.entity_id)}`, {
      method: 'PUT',
      body: { doc },
    })
    delete editing.value[r.entity_id]
    toast.success(`Saved ${doc.symbol}`)
    await refresh()
  } catch (e: unknown) {
    const err = e as { data?: { statusMessage?: string } }
    toast.error(err.data?.statusMessage ?? 'Save failed')
  }
}

async function deleteRow(r: TerrainRow) {
  const ok = await confirmRef.value?.ask({
    title: `Delete tile '${r.symbol}' (${r.name})?`,
    body: 'Rooms using this symbol in layouts will show an unrecognized symbol.',
    confirmLabel: 'Delete',
    danger: true,
  })
  if (!ok) return
  try {
    await $fetch(`/api/entities/terrain/${encodeURIComponent(r.entity_id)}`, { method: 'DELETE' })
    toast.success(`Deleted ${r.symbol}`)
    await refresh()
  } catch (e: unknown) {
    const err = e as { data?: { statusMessage?: string } }
    toast.error(err.data?.statusMessage ?? 'Delete failed')
  }
}

function field<K extends keyof TerrainRow>(r: TerrainRow, key: K): TerrainRow[K] {
  return (editing.value[r.entity_id]?.[key] ?? r[key]) as TerrainRow[K]
}

function setField<K extends keyof TerrainRow>(r: TerrainRow, key: K, value: TerrainRow[K]) {
  editing.value[r.entity_id] = { ...(editing.value[r.entity_id] ?? {}), [key]: value }
}

const { data: roomsData } = await useFetch<{
  rows: Array<{ entity_id: string; doc: { region_id?: string; room_id?: number; name?: string; width?: number; height?: number; layout?: unknown } }>
}>('/api/entities/room', { query: { limit: 500 } })

const validationResults = ref<Array<{ entity_id: string; region_id: string; room_id: number; name: string; issues: string[] }> | null>(null)

function validateLayouts() {
  const palette = new Set(rows.value.map((r) => r.symbol))
  palette.add(' ')
  const results: Array<{ entity_id: string; region_id: string; room_id: number; name: string; issues: string[] }> = []
  for (const r of roomsData.value?.rows ?? []) {
    const region = String(r.doc.region_id ?? '')
    const roomId = Number(r.doc.room_id ?? 0)
    const name = String(r.doc.name ?? '')
    const width = Number(r.doc.width ?? 0)
    const height = Number(r.doc.height ?? 0)
    const issues: string[] = []
    const parsed = r.doc.layout
    if (parsed === undefined || parsed === null) continue
    if (!Array.isArray(parsed)) {
      issues.push('layout is not an array')
      results.push({ entity_id: r.entity_id, region_id: region, room_id: roomId, name, issues })
      continue
    }
    const rowsArr = parsed as string[]
    if (rowsArr.length !== height) {
      issues.push(`row count ${rowsArr.length} != height ${height}`)
    }
    for (let i = 0; i < rowsArr.length; i++) {
      if (rowsArr[i]!.length !== width) {
        issues.push(`row ${i} length ${rowsArr[i]!.length} != width ${width}`)
      }
    }
    const unknown = new Set<string>()
    for (const row of rowsArr) {
      for (const c of row) {
        if (!palette.has(c)) unknown.add(c)
      }
    }
    if (unknown.size) issues.push(`unrecognized symbols: ${[...unknown].join(' ')}`)
    if (issues.length) results.push({ entity_id: r.entity_id, region_id: region, room_id: roomId, name, issues })
  }
  validationResults.value = results
  if (!results.length) toast.success('All layouts look good')
  else toast.info(`${results.length} room(s) with layout issues`)
}
</script>

<template>
  <div class="space-y-2">
    <div v-if="invalidSymbols.length" class="notice notice-warn">
      These tile symbols are not one printable character: {{ invalidSymbolList }}. The server reads only the first byte of a symbol, so rooms will misread them.
    </div>

    <div class="toolbar">
      <p class="flex-1 min-w-0">
        Global fallback terrain tiles used in room layouts.
        Each region may override these in the
        <NuxtLink to="/world/regions">region editor</NuxtLink>
        via <code>floor_palette</code>.
      </p>
      <UiButton size="sm" @click="validateLayouts">Validate all layouts</UiButton>
    </div>

    <UiPanel title="New tile">
      <div class="w-full grid grid-cols-2 md:grid-cols-4 xl:grid-cols-9 gap-2 items-end">
        <label>
          <span class="block mb-1">Symbol</span>
          <input
            v-model="newRow.symbol"
            maxlength="1"
            class="w-full font-mono text-center text-lg"
            :class="newSymbolInvalid ? 'is-invalid' : ''"
          />
          <span v-if="newSymbolInvalid" class="block mt-1 text-error">Use one plain character such as # or ~</span>
        </label>
        <label class="md:col-span-2">
          <span class="block mb-1">Name</span>
          <input v-model="newRow.name" class="w-full" />
        </label>
        <label>
          <span class="block mb-1">Foreground</span>
          <AdminAnsiColorSelect :model-value="newRow.color" @update:model-value="(v: string) => (newRow.color = v)" />
        </label>
        <label>
          <span class="block mb-1">Background</span>
          <AdminAnsiColorSelect :model-value="newRow.bg_color" background @update:model-value="(v: string) => (newRow.bg_color = v)" />
        </label>
        <label>
          <span class="block mb-1">Move cost</span>
          <input v-model.number="newRow.move_cost" type="number" min="1" class="w-full" />
        </label>
        <label class="flex items-center gap-2 pb-1">
          <input v-model="newRow.blocks_move" type="checkbox" />
          <span>Blocks move</span>
        </label>
        <label class="flex items-center gap-2 pb-1">
          <input v-model="newRow.blocks_sight" type="checkbox" />
          <span>Blocks sight</span>
        </label>
        <div class="flex items-center gap-3 pb-1">
          <span
            class="inline-block w-8 h-8 text-center text-lg font-bold font-mono border border-shadow leading-8"
            :style="tilePreviewStyle(newRow.color, newRow.bg_color)"
          >{{ newRow.symbol || '?' }}</span>
          <UiButton variant="primary" @click="addRow">Add tile</UiButton>
        </div>
      </div>
    </UiPanel>

    <div class="listview-box">
      <table class="listview">
        <thead>
          <tr>
            <th class="w-12">Tile</th>
            <th>Symbol</th>
            <th>Name</th>
            <th class="w-44">Foreground</th>
            <th class="w-44">Background</th>
            <th class="w-20">Move cost</th>
            <th class="w-16">Blocks move</th>
            <th class="w-16">Blocks sight</th>
            <th class="w-24"></th>
          </tr>
        </thead>
        <tbody>
          <tr v-if="!rows.length">
            <td colspan="9" class="text-center text-dim py-3">No tiles yet. Add one above.</td>
          </tr>
          <tr v-for="r in rows" :key="r.entity_id">
            <td>
              <div
                class="w-8 h-8 inline-flex items-center justify-center font-mono border border-shadow"
                :style="tilePreviewStyle(field(r, 'color'), field(r, 'bg_color'))"
              >
                {{ r.symbol === ' ' ? '·' : r.symbol }}
              </div>
            </td>
            <td class="font-mono">
              <NuxtLink
                v-if="editing[r.entity_id]?.symbol === undefined"
                :to="`/entities/terrain/${encodeURIComponent(r.entity_id)}`"
              >{{ r.symbol === ' ' ? '(space)' : r.symbol }}</NuxtLink>
              <template v-else>
                <input
                  :value="field(r, 'symbol')"
                  maxlength="1"
                  class="w-full font-mono text-center"
                  :class="isSymbolValid(String(field(r, 'symbol'))) ? '' : 'is-invalid'"
                  @input="setField(r, 'symbol', ($event.target as HTMLInputElement).value)"
                />
                <span v-if="!isSymbolValid(String(field(r, 'symbol')))" class="block text-error">Use one plain character such as # or ~</span>
              </template>
            </td>
            <td>
              <input
                :value="field(r, 'name') as string"
                class="w-full"
                @input="setField(r, 'name', ($event.target as HTMLInputElement).value)"
              />
            </td>
            <td class="w-44">
              <AdminAnsiColorSelect
                :model-value="field(r, 'color') as string"
                @update:model-value="(v: string) => setField(r, 'color', v)"
              />
            </td>
            <td class="w-44">
              <AdminAnsiColorSelect
                :model-value="field(r, 'bg_color') as string"
                background
                @update:model-value="(v: string) => setField(r, 'bg_color', v)"
              />
            </td>
            <td>
              <input
                :value="field(r, 'move_cost') as number"
                type="number"
                min="1"
                class="w-16"
                @input="setField(r, 'move_cost', Number(($event.target as HTMLInputElement).value))"
              />
            </td>
            <td>
              <input
                :checked="field(r, 'blocks_move') as boolean"
                type="checkbox"
                @change="setField(r, 'blocks_move', ($event.target as HTMLInputElement).checked)"
              />
            </td>
            <td>
              <input
                :checked="field(r, 'blocks_sight') as boolean"
                type="checkbox"
                @change="setField(r, 'blocks_sight', ($event.target as HTMLInputElement).checked)"
              />
            </td>
            <td class="text-right whitespace-nowrap">
              <button type="button" class="btn-link mr-4" @click="saveRow(r)">Save</button>
              <button type="button" class="btn-link btn-danger" @click="deleteRow(r)">Delete</button>
            </td>
          </tr>
        </tbody>
      </table>
    </div>

    <div v-if="validationResults" class="p-3 panel">
      <h3 class="font-bold mb-2">Layout validation</h3>
      <div v-if="!validationResults.length" class="text-navy">All layouts look good.</div>
      <ul v-else class="space-y-2">
        <li v-for="r in validationResults" :key="r.entity_id" class="border-l-2 border-warn pl-3">
          <NuxtLink :to="`/entities/room/${encodeURIComponent(r.entity_id)}`" class="font-mono">{{ r.region_id }}::{{ r.room_id }} {{ r.name }}</NuxtLink>
          <ul class="ml-4 mt-1">
            <li v-for="(iss, i) in r.issues" :key="i" class="font-mono">• {{ iss }}</li>
          </ul>
        </li>
      </ul>
    </div>

    <UiConfirmDialog ref="confirmRef" />
  </div>
</template>
