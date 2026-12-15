<script setup lang="ts">
import type { GraphExit, GraphRoom } from '~/utils/roomGraph'
import { resolveWikiId } from '~/utils/wikiId'
import type { ConfirmOptions } from '~/components/ui/UiConfirmDialog.vue'
import type { Terrain } from './AsciiGridPreview.vue'
import { applyReciprocalChange, oppositeDirection, planReciprocalExits, type ExitDoc, type ExitLink, type ReciprocalChange } from '~/utils/reciprocalExits'
import ScriptPicker from './ScriptPicker.vue'

type RoomExitDoc = ExitDoc

interface ExitRow {
  direction: string
  target: string
  dest_x: number
  dest_y: number
  is_one_way: boolean
  is_portal: boolean
  auto_trigger: boolean
  portal_name: string
}

interface SpawnRow {
  x: number | ''
  y: number | ''
  type: string
  template_id: string
  respawn_time: number
  is_respawning: boolean
  override: string
}

interface ScriptRef {
  on_enter: string | null
  on_exit: string | null
  on_pulse: string | null
}

type RoomDoc = Record<string, unknown>
type RoomRecord = { doc: RoomDoc; parent_id: string | null }

interface RegionRoom extends GraphRoom {
  zone_id?: number | null
  layout?: string[]
  spawns?: Array<{ x: number; y: number; type: string; template_id?: string | null }>
}

interface TerrainRow {
  symbol: string
  name: string
  color: string | null
  blocks_move: boolean
}

type TabKey = 'identity' | 'layout' | 'map' | 'exits' | 'spawns' | 'scripts' | 'advanced'
type JsonKey = 'meta' | 'floor_legend' | 'rules'
type ExitState = 'ok' | 'empty' | 'self' | 'missing' | 'foreign'

const TABS: Array<{ key: TabKey; label: string }> = [
  { key: 'identity', label: 'Identity' },
  { key: 'layout', label: 'Layout' },
  { key: 'map', label: 'Map' },
  { key: 'exits', label: 'Exits' },
  { key: 'spawns', label: 'Spawns' },
  { key: 'scripts', label: 'Scripts' },
  { key: 'advanced', label: 'Advanced' },
]

const JSON_FIELDS: Array<{ key: JsonKey; label: string; help: string }> = [
  { key: 'meta', label: 'meta', help: 'Per-room tuning keys read by Lua through get_meta.' },
  { key: 'floor_legend', label: 'floor_legend', help: 'Overrides the global palette for this room only: a character mapped to a terrain symbol.' },
  { key: 'rules', label: 'rules', help: 'allowDrop, allowPickup and maxItemsOnGround.' },
]

const DIRECTIONS = ['north', 'south', 'east', 'west', 'up', 'down']
const SPAWN_TYPES = ['mob', 'npc', 'item', 'interactable']
const MAX_SIZE = 200
const EXIT_PROBLEMS: Record<Exclude<ExitState, 'ok'>, string> = {
  empty: 'Pick a room',
  self: 'An exit cannot lead back into this room',
  missing: 'No such room in this region',
  foreign: 'Exits only link rooms in the same region',
}

const props = defineProps<{ entityId: string }>()
const emit = defineEmits<{ close: [] }>()

function safeDecode(raw: string) {
  try {
    return decodeURIComponent(raw)
  } catch {
    return raw
  }
}

const toast = useToast()
const confirmRef = ref<{ ask: (opts: ConfirmOptions) => Promise<boolean> } | null>(null)

const key = computed(() => safeDecode(props.entityId))
const regionId = computed(() => key.value.split('::')[0] ?? '')
const roomId = computed(() => Number(key.value.split('::')[1] ?? 0))

const roomUrl = () => `/api/entities/room/${encodeURIComponent(key.value)}`

const roomFetch = useFetch<{ record: RoomRecord }>(roomUrl)
const graphFetch = useFetch<{ rooms: RegionRoom[]; exits: GraphExit[] }>(
  () => `/api/rooms/graph?region_id=${encodeURIComponent(regionId.value)}`,
)
const terrainsFetch = useFetch<{ rows: Array<{ entity_id: string; doc: Record<string, unknown> }> }>(
  () => '/api/entities/terrain',
  { query: { limit: 500 } },
)
const zonesFetch = useFetch<{ rows: Array<{ entity_id: string; doc: Record<string, unknown> }> }>(
  () => '/api/entities/zone',
  { query: { limit: 500 } },
)
await Promise.all([roomFetch, graphFetch, terrainsFetch, zonesFetch])
const { data: roomData, error: loadError } = roomFetch
if (loadError.value || !roomData.value?.record) {
  throw createError({ statusCode: 404, statusMessage: `Room ${props.entityId} not found` })
}
const { data: graphData, refresh: refreshGraph } = graphFetch
const { data: terrainsData } = terrainsFetch
const { data: zonesData } = zonesFetch

const terrains = computed<TerrainRow[]>(() =>
  (terrainsData.value?.rows ?? []).map((r) => ({
    symbol: String(r.doc.symbol ?? r.entity_id),
    name: String(r.doc.name ?? ''),
    color: r.doc.color == null ? null : String(r.doc.color),
    blocks_move: r.doc.blocks_move === true,
  })),
)

const regionRooms = computed(() =>
  [...(graphData.value?.rooms ?? [])].sort((a, b) => a.room_id - b.room_id),
)
const roomIds = computed(() => new Set(regionRooms.value.map((r) => r.room_id)))
const roomName = (id: number) => regionRooms.value.find((r) => r.room_id === id)?.name ?? ''

const zonesInRegion = computed(() =>
  (zonesData.value?.rows ?? [])
    .filter((z) => String(z.doc.region_id ?? '') === regionId.value)
    .map((z) => ({ zone_id: Number(z.doc.zone_id ?? 0), name: String(z.doc.name ?? '') }))
    .sort((a, b) => a.zone_id - b.zone_id),
)

const draft = reactive({
  name: '',
  description: '',
  terrain: '',
  width: 0,
  height: 0,
  spawn_x: null as number | null,
  spawn_y: null as number | null,
  zone_id: 0,
})
const canvas = ref<string[][]>([])
const scripts = ref<ScriptRef>({ on_enter: null, on_exit: null, on_pulse: null })
const exits = ref<ExitRow[]>([])
const spawns = ref<SpawnRow[]>([])
const advanced = reactive<Record<JsonKey, string>>({ meta: '', floor_legend: '', rules: '' })
const advancedErrors = reactive<Record<JsonKey, string | null>>({ meta: null, floor_legend: null, rules: null })
const parentId = ref('')

const baseline = ref('')
const baselineRecord = ref<RoomRecord>({ doc: {}, parent_id: null })
const savedExitRows = ref<ExitRow[]>([])
const storedIssues = ref<string[]>([])

const tab = ref<TabKey>('identity')
const saving = ref(false)
const error = ref<string | null>(null)
const rawOpen = ref(false)
const rawText = ref('')
const rawError = ref<string | null>(null)

function toInt(raw: unknown, fallback: number) {
  if (raw === '' || raw === null || raw === undefined) return fallback
  const n = Math.floor(Number(raw))
  return Number.isFinite(n) ? n : fallback
}

function clampInt(raw: unknown, min: number, max: number, fallback: number) {
  const n = toInt(raw, NaN)
  return Number.isFinite(n) ? Math.min(max, Math.max(min, n)) : fallback
}

function isRecord(v: unknown): v is Record<string, unknown> {
  return !!v && typeof v === 'object' && !Array.isArray(v)
}

function isSingleAscii(symbol: string) {
  return symbol.length === 1 && symbol.charCodeAt(0) > 0x20 && symbol.charCodeAt(0) < 0x7f
}

function jsonText(v: unknown) {
  return isRecord(v) && Object.keys(v).length ? JSON.stringify(v, null, 2) : ''
}

function exitRow(direction: string, e: Partial<RoomExitDoc> = {}): ExitRow {
  return {
    direction,
    target: e.target_room === undefined || e.target_room === null ? '' : String(e.target_room),
    dest_x: e.dest_x ?? -1,
    dest_y: e.dest_y ?? -1,
    is_one_way: Boolean(e.is_one_way),
    is_portal: Boolean(e.is_portal),
    auto_trigger: e.auto_trigger === undefined ? true : Boolean(e.auto_trigger),
    portal_name: e.portal_name ?? '',
  }
}

const palette = computed(() => new Map(terrains.value.map((t) => [t.symbol, t])))
const defaultTile = computed(() => {
  if (palette.value.has(draft.terrain)) return draft.terrain
  if (palette.value.has('.')) return '.'
  return terrains.value[0]?.symbol ?? '.'
})

const gridWidth = computed(() => clampInt(draft.width, 0, MAX_SIZE, 0))
const gridHeight = computed(() => clampInt(draft.height, 0, MAX_SIZE, 0))

const layout = computed<string[]>(() => {
  const rows: string[] = []
  for (let y = 0; y < gridHeight.value; y++) {
    const line = canvas.value[y] ?? []
    let row = ''
    for (let x = 0; x < gridWidth.value; x++) row += line[x] ?? '.'
    rows.push(row)
  }
  return rows
})

function setLayout(rows: string[]) {
  const next = canvas.value.map((line) => [...line])
  for (let y = 0; y < gridHeight.value; y++) {
    const cells = [...(rows[y] ?? '')]
    const line = next[y] ?? []
    for (let x = 0; x < gridWidth.value; x++) {
      const ch = cells[x]
      line[x] = ch === undefined || ch === ' ' ? '.' : ch
    }
    next[y] = line
  }
  canvas.value = next
}

const layoutModel = computed({ get: () => layout.value, set: (rows: string[]) => setLayout(rows) })

function serialize() {
  return JSON.stringify([draft, layout.value, scripts.value, exits.value, spawns.value, advanced, parentId.value])
}

function findStoredIssues(doc: RoomDoc) {
  const out: string[] = []
  const rows = Array.isArray(doc.layout) ? doc.layout.map(String) : []
  const w = toInt(doc.width, 0)
  const h = toInt(doc.height, 0)
  if (!rows.length) {
    if (w > 0 && h > 0) out.push(`This room is ${w}×${h} but has no layout, so every tile is impassable in game. Saving fills it with ".".`)
    return out
  }
  const short = rows.reduce((n, r, i) => n + (i < h && [...r].length < w ? 1 : 0), 0) + Math.max(0, h - rows.length)
  if (w > 0 && h > 0 && short) {
    out.push(`The saved layout does not fill its ${w}×${h} size: ${short} row(s) are short or missing. Those cells are impassable in game; saving pads them with ".".`)
  }
  if (rows.length > h && h > 0) out.push('The saved layout has more rows than the room is tall. The extra row(s) are ignored in game; saving drops them.')
  return out
}

function hydrate(record: { doc: RoomDoc; parent_id: string | null }, keepBaseline = false) {
  const d = record.doc
  const text = (v: unknown) => (v === undefined || v === null ? '' : String(v))
  draft.name = text(d.name)
  draft.description = text(d.description)
  draft.terrain = text(d.terrain)
  draft.width = clampInt(d.width, 0, MAX_SIZE, 0)
  draft.height = clampInt(d.height, 0, MAX_SIZE, 0)
  draft.spawn_x = typeof d.spawn_x === 'number' ? d.spawn_x : null
  draft.spawn_y = typeof d.spawn_y === 'number' ? d.spawn_y : null
  draft.zone_id = clampInt(d.zone_id, 0, 99999, 0)
  canvas.value = Array.isArray(d.layout) ? d.layout.map((row) => (typeof row === 'string' ? [...row] : [])) : []

  const s = (isRecord(d.scripts) ? d.scripts : {}) as Partial<ScriptRef>
  scripts.value = { on_enter: s.on_enter ?? null, on_exit: s.on_exit ?? null, on_pulse: s.on_pulse ?? null }

  const exitMap = (isRecord(d.exits) ? d.exits : {}) as Record<string, Partial<RoomExitDoc>>
  exits.value = Object.entries(exitMap).map(([direction, e]) => exitRow(direction, e ?? {}))

  spawns.value = (Array.isArray(d.spawns) ? d.spawns : [])
    .filter(isRecord)
    .map((s) => ({
      x: s.x === undefined ? '' : toInt(s.x, 0),
      y: s.y === undefined ? '' : toInt(s.y, 0),
      type: String(s.type ?? ''),
      template_id: String(s.template_id ?? ''),
      respawn_time: toInt(s.respawn_time, 30),
      is_respawning: s.is_respawning === undefined ? true : s.is_respawning === true,
      override: jsonText(s.override),
    }))

  for (const f of JSON_FIELDS) {
    advanced[f.key] = jsonText(d[f.key])
    advancedErrors[f.key] = null
  }
  parentId.value = record.parent_id ?? ''
  rawError.value = null

  if (!keepBaseline) {
    baseline.value = serialize()
    baselineRecord.value = { doc: JSON.parse(JSON.stringify(d)), parent_id: record.parent_id ?? null }
    savedExitRows.value = exits.value.map((e) => ({ ...e }))
    storedIssues.value = findStoredIssues(d)
  }
}

hydrate(roomData.value.record)

const dirty = computed(() => serialize() !== baseline.value)

useDirtyGuard(dirty)
useStatusText(() => (dirty.value ? 'Modified' : ''))

const painterSpawns = computed(() => spawns.value
  .filter((s) => s.x !== '' && s.y !== '')
  .map((s) => ({ x: Number(s.x), y: Number(s.y), type: s.type, template_id: s.template_id })))

const usedSymbols = computed(() => {
  const used = new Set<string>()
  for (const row of layout.value) for (const ch of row) if (ch !== ' ') used.add(ch)
  return [...used]
})
const unknownSymbols = computed(() => usedSymbols.value.filter((c) => !palette.value.has(c)))
const nonAsciiSymbols = computed(() => usedSymbols.value.filter((c) => !isSingleAscii(c)))
const badPaletteSymbols = computed(() => terrains.value.filter((t) => !isSingleAscii(t.symbol)))

const entryWarnings = computed(() => {
  const out: string[] = []
  if (draft.spawn_x === null || draft.spawn_y === null) return out
  const x = draft.spawn_x
  const y = draft.spawn_y
  if (x < 0 || y < 0 || x >= gridWidth.value || y >= gridHeight.value) {
    out.push(`The entry point (${x}, ${y}) is outside the room. Players would arrive on an invalid tile.`)
    return out
  }
  const tile = palette.value.get(layout.value[y]?.[x] ?? '')
  if (tile?.blocks_move) out.push(`The entry point (${x}, ${y}) is on "${tile.symbol}" ${tile.name}, which blocks movement.`)
  return out
})

function commitSize() {
  draft.width = clampInt(draft.width, 0, MAX_SIZE, draft.width)
  draft.height = clampInt(draft.height, 0, MAX_SIZE, draft.height)
}

function setEntry(axis: 'spawn_x' | 'spawn_y', raw: string) {
  const n = raw === '' ? NaN : Number(raw)
  draft[axis] = Number.isFinite(n) ? Math.floor(n) : null
}

function editLayoutText(text: string) {
  const rows = text.replace(/\r/g, '').split('\n')
  while (rows.length && !rows[rows.length - 1]!.trim()) rows.pop()
  const widest = rows.reduce((m, r) => Math.max(m, [...r].length), 0)
  draft.width = Math.max(gridWidth.value, widest, 1)
  draft.height = Math.max(gridHeight.value, rows.length, 1)
  setLayout(rows)
}

function addRow() {
  draft.height = Math.min(MAX_SIZE, gridHeight.value + 1)
}

function fillAll() {
  const w = Math.max(gridWidth.value, 1)
  setLayout(Array.from({ length: Math.max(gridHeight.value, 1) }, () => defaultTile.value.repeat(w)))
}

function parseRoomRef(raw: string): { id: number | null; foreign: string | null } {
  const text = resolveWikiId(raw).trim()
  if (!text) return { id: null, foreign: null }
  const full = /^([A-Za-z0-9_-]+)::(\d+)$/.exec(text)
  if (full) {
    return { id: Number(full[2]), foreign: full[1] === regionId.value ? null : full[1] ?? null }
  }
  return /^\d+$/.test(text) ? { id: Number(text), foreign: null } : { id: null, foreign: null }
}

function exitState(e: ExitRow): ExitState {
  const ref = parseRoomRef(e.target)
  if (ref.foreign) return 'foreign'
  if (ref.id === null) return 'empty'
  if (ref.id === roomId.value) return 'self'
  return roomIds.value.has(ref.id) ? 'ok' : 'missing'
}

const exitTargetId = (e: ExitRow) => parseRoomRef(e.target).id

const duplicateDirections = computed(() => {
  const count = new Map<string, number>()
  for (const e of exits.value) count.set(e.direction, (count.get(e.direction) ?? 0) + 1)
  return [...count].filter(([, n]) => n > 1).map(([d]) => d as string)
})

const exitErrors = computed(() => [
  ...duplicateDirections.value.map((d) => `Two exits both use "${d}". Each direction can hold one exit.`),
  ...exits.value.filter((e) => exitState(e) !== 'ok').map((e) => `${e.direction}: ${EXIT_PROBLEMS[exitState(e)]}.`),
])

const removedExits = computed(() =>
  savedExitRows.value.filter((s) =>
    !exits.value.some((e) => e.direction === s.direction && exitTargetId(e) === exitTargetId(s)),
  ),
)

function addExit() {
  const used = new Set(exits.value.map((e) => e.direction))
  exits.value.push(exitRow(DIRECTIONS.find((d) => !used.has(d)) ?? 'north'))
}

function restoreExit(row: ExitRow) {
  exits.value.push({ ...row })
}

function spawnIssue(s: SpawnRow): string {
  if (s.x === '' || s.y === '') return 'Set both x and y'
  if (s.x < 0 || s.y < 0 || s.x >= gridWidth.value || s.y >= gridHeight.value) return 'Outside the room grid'
  if (!s.template_id.trim()) return 'Pick a template'
  return ''
}

const spawnHints = computed(() => {
  const out: string[] = []
  const seen = new Set<string>()
  for (const s of spawns.value) {
    if (s.x === '' || s.y === '') continue
    if (seen.has(`${s.x},${s.y}`)) out.push(`Two spawns share (${s.x}, ${s.y}); only one is kept in game.`)
    seen.add(`${s.x},${s.y}`)
    const tile = palette.value.get(layout.value[Number(s.y)]?.[Number(s.x)] ?? '')
    if (s.type !== 'interactable' && tile?.blocks_move && !spawnIssue(s)) {
      out.push(`Spawn at (${s.x}, ${s.y}) is on "${tile.symbol}" ${tile.name}, which blocks movement.`)
    }
  }
  return out
})

const spawnErrors = computed(() =>
  spawns.value.flatMap((s, i) => {
    const issue = spawnIssue(s)
    if (issue) return [`Spawn ${i + 1}: ${issue}`]
    if (!s.override.trim()) return []
    try {
      return isRecord(JSON.parse(s.override)) ? [] : [`Spawn ${i + 1}: override must be a JSON object`]
    } catch {
      return [`Spawn ${i + 1}: override is not valid JSON`]
    }
  }),
)

function addSpawn() {
  const taken = new Set(spawns.value.map((s) => `${s.x},${s.y}`))
  let x = 0
  while (taken.has(`${x},0`) && x + 1 < gridWidth.value) x++
  spawns.value.push({ x, y: 0, type: 'mob', template_id: '', respawn_time: 30, is_respawning: true, override: '' })
}

function parseAdvanced(field: JsonKey): Record<string, unknown> | null | undefined {
  const raw = advanced[field].trim()
  if (!raw) {
    advancedErrors[field] = null
    return undefined
  }
  try {
    const parsed = JSON.parse(raw)
    if (!isRecord(parsed)) throw new Error('must be a JSON object')
    advancedErrors[field] = null
    return parsed
  } catch (e) {
    advancedErrors[field] = e instanceof Error ? e.message : 'Invalid JSON'
    return null
  }
}

function buildDoc(base: RoomDoc) {
  const doc: RoomDoc = {
    ...base,
    region_id: regionId.value,
    room_id: roomId.value,
    name: draft.name,
    description: draft.description,
    width: gridWidth.value,
    height: gridHeight.value,
    layout: layout.value,
    zone_id: draft.zone_id,
    scripts: { ...scripts.value },
  }
  if (draft.terrain) doc.terrain = draft.terrain
  else delete doc.terrain
  if (draft.spawn_x !== null) doc.spawn_x = draft.spawn_x
  else delete doc.spawn_x
  if (draft.spawn_y !== null) doc.spawn_y = draft.spawn_y
  else delete doc.spawn_y

  const exitMap: Record<string, RoomExitDoc> = {}
  for (const e of exits.value) {
    exitMap[e.direction] = {
      target_room: exitTargetId(e) ?? 0,
      dest_x: e.dest_x,
      dest_y: e.dest_y,
      is_one_way: e.is_one_way,
      is_portal: e.is_portal,
      auto_trigger: e.auto_trigger,
      ...(e.is_portal && e.portal_name.trim() ? { portal_name: e.portal_name.trim() } : {}),
    }
  }
  doc.exits = exitMap

  doc.spawns = spawns.value.map((s) => {
    const spawn: Record<string, unknown> = {
      x: Number(s.x),
      y: Number(s.y),
      type: s.type,
      template_id: resolveWikiId(s.template_id),
      respawn_time: toInt(s.respawn_time, 30),
      is_respawning: s.is_respawning,
    }
    if (s.override.trim()) spawn.override = JSON.parse(s.override)
    return spawn
  })

  for (const f of JSON_FIELDS) {
    const value = parseAdvanced(f.key)
    if (value === undefined) delete doc[f.key]
    else if (value !== null) doc[f.key] = value
  }
  return doc
}

async function syncReciprocalExits(saved: Record<string, RoomExitDoc>) {
  const notes: string[] = []
  const before: ExitLink[] = savedExitRows.value
    .filter((e) => exitState(e) === 'ok')
    .map((e) => ({ direction: e.direction, target: exitTargetId(e) ?? 0, twoWay: !e.is_one_way }))
  const after: ExitLink[] = Object.entries(saved)
    .map(([direction, e]) => ({ direction, target: Number(e.target_room), twoWay: !e.is_one_way }))
    .filter((a) => a.target !== roomId.value)
  const arrival = { dest_x: draft.spawn_x ?? -1, dest_y: draft.spawn_y ?? -1 }

  const byRoom = new Map<number, ReciprocalChange[]>()
  for (const change of planReciprocalExits(roomId.value, before, after)) {
    byRoom.set(change.roomId, [...(byRoom.get(change.roomId) ?? []), change])
  }

  for (const [id, changes] of byRoom) {
    const url = `/api/entities/room/${encodeURIComponent(`${regionId.value}::${id}`)}`
    const res = await $fetch<{ record: RoomRecord }>(url).catch(() => null)
    if (!res) {
      notes.push(`Room #${id} could not be loaded, so its matching exit was left as it was.`)
      continue
    }
    const exits = { ...((isRecord(res.record.doc.exits) ? res.record.doc.exits : {}) as Record<string, RoomExitDoc>) }
    let changed = false
    for (const change of changes) {
      const forward = oppositeDirection(change.direction)
      const outcome = applyReciprocalChange(exits, roomId.value, change, {
        ...arrival,
        is_portal: Boolean(forward ? saved[forward]?.is_portal : false),
      })
      if (outcome === 'removed') {
        changed = true
        notes.push(`Removed the matching ${change.direction} exit from room #${id}.`)
      } else if (outcome === 'added') {
        changed = true
        notes.push(`Added a matching ${change.direction} exit to room #${id}.`)
      } else if (outcome === 'occupied') {
        notes.push(`Room #${id} already has a ${change.direction} exit elsewhere, so it does not lead back here.`)
      } else if (outcome === 'not-ours') {
        notes.push(`Room #${id} has a ${change.direction} exit that leads elsewhere, so it was left alone.`)
      }
    }
    if (!changed) continue
    const ok = await $fetch(url, {
      method: 'PUT',
      body: { doc: { ...res.record.doc, exits }, parent_id: res.record.parent_id },
    }).then(() => true).catch(() => false)
    if (!ok) notes.push(`Could not update room #${id}; add its exit by hand.`)
  }
  return notes
}
async function save() {
  if (!draft.name.trim()) {
    tab.value = 'identity'
    toast.error('Give the room a name before saving')
    return
  }
  if (!(gridWidth.value > 0 && gridHeight.value > 0)) {
    tab.value = 'identity'
    toast.error('Set a width and height of at least 1')
    return
  }
  if (exitErrors.value.length) {
    tab.value = 'exits'
    toast.error(exitErrors.value[0] ?? 'Fix the exits first')
    return
  }
  if (spawnErrors.value.length) {
    tab.value = 'spawns'
    toast.error(spawnErrors.value[0] ?? 'Fix the spawns first')
    return
  }
  const badJson = JSON_FIELDS.find((f) => advancedErrors[f.key])
  if (badJson) {
    tab.value = 'advanced'
    toast.error(`${badJson.label}: ${advancedErrors[badJson.key]}`)
    return
  }

  saving.value = true
  error.value = null
  try {
    const latest = await $fetch<{ record: RoomRecord }>(roomUrl())
    const doc = buildDoc(latest.record.doc)
    const res = await $fetch<{ record: RoomRecord }>(roomUrl(), {
      method: 'PUT',
      body: { doc, parent_id: parentId.value.trim() || null },
    })
    const notes = await syncReciprocalExits(doc.exits as Record<string, RoomExitDoc>)
    hydrate(res.record)
    await refreshGraph()
    toast.success('Saved')
    for (const note of notes) toast.info(note)
  } catch (e: unknown) {
    const err = e as { data?: { statusMessage?: string }; message?: string }
    error.value = err.data?.statusMessage ?? err.message ?? 'Save failed'
    toast.error(error.value)
  } finally {
    saving.value = false
  }
}

function openRaw() {
  rawText.value = JSON.stringify(buildDoc(baselineRecord.value.doc), null, 2)
  rawError.value = null
  rawOpen.value = true
}

function applyRaw() {
  let parsed: unknown
  try {
    parsed = JSON.parse(rawText.value)
  } catch (e) {
    rawError.value = e instanceof Error ? e.message : 'Invalid JSON'
    return
  }
  if (!isRecord(parsed)) {
    rawError.value = 'The document must be a JSON object'
    return
  }
  if (parsed.region_id !== regionId.value || Number(parsed.room_id) !== roomId.value) {
    rawError.value = 'region_id and room_id cannot change here: the document is stored under this room.'
    return
  }
  hydrate({ doc: parsed, parent_id: parentId.value }, true)
  rawOpen.value = false
}

const graphExits = computed(() => graphData.value?.exits ?? [])
const outgoing = computed(() => graphExits.value.filter((e) => e.from_room_id === roomId.value))
const incoming = computed(() => graphExits.value.filter((e) => e.to_room_id === roomId.value && e.from_room_id !== roomId.value))

const { creating, createRoom } = useCreateRoom((opts) => confirmRef.value?.ask(opts) ?? Promise.resolve(false))

async function createRoomFrom(fromRoomId: number | null, direction: string | null) {
  const newId = await createRoom({ regionId: regionId.value, fromRoomId, direction, floor: defaultTile.value })
  if (newId === null) return
  await refreshGraph()
  if (fromRoomId === roomId.value && direction) {
    const forward = exits.value.find((e) => e.direction === direction)
    if (forward) forward.target = String(newId)
    else exits.value.push(exitRow(direction, { target_room: newId }))
  }
}
</script>

<template>
  <div class="space-y-2">
    <UiEditorBar
      :title="`#${roomId} ${draft.name || 'Untitled room'}`"
      :subtitle="regionId"
      :dirty="dirty"
      :saving="saving"
      @back="emit('close')"
      @save="save"
    >
      <template #actions>
        <UiButton size="sm" :disabled="!dirty || saving" @click="hydrate(baselineRecord)">Revert</UiButton>
      </template>
    </UiEditorBar>

    <p v-if="error" class="notice notice-error">{{ error }}</p>

    <UiTabs :tabs="TABS" :model-value="tab" @update:model-value="(v: string) => (tab = v as TabKey)" />

    <div v-if="tab === 'identity'" class="tabpane space-y-2">
      <UiPanel title="Room">
        <div class="grid grid-cols-1 md:grid-cols-3 gap-3 w-full">
          <label class="block md:col-span-2">
            <span class="block mb-1">Name</span>
            <input v-model="draft.name" class="w-full" />
          </label>
          <label class="block">
            <span class="block mb-1">Zone</span>
            <select v-model.number="draft.zone_id" class="w-full">
              <option :value="0">None (a loose room)</option>
              <option v-for="z in zonesInRegion" :key="z.zone_id" :value="z.zone_id">#{{ z.zone_id }} — {{ z.name }}</option>
            </select>
          </label>
          <div class="md:col-span-3">
            <span class="block mb-1">Description</span>
            <AdminWikiText v-model="draft.description" :rows="4" />
          </div>
        </div>
      </UiPanel>

      <UiPanel title="Size and entry point">
        <div class="w-full">
          <div class="grid grid-cols-2 md:grid-cols-4 gap-3">
            <label class="block">
              <span class="block mb-1">Width (tiles)</span>
              <input v-model.number="draft.width" type="number" min="0" :max="MAX_SIZE" class="w-full" @change="commitSize" />
            </label>
            <label class="block">
              <span class="block mb-1">Height (tiles)</span>
              <input v-model.number="draft.height" type="number" min="0" :max="MAX_SIZE" class="w-full" @change="commitSize" />
            </label>
            <label class="block">
              <span class="block mb-1">Entry X</span>
              <input :value="draft.spawn_x ?? ''" type="number" min="0" placeholder="centre" class="w-full" @input="setEntry('spawn_x', ($event.target as HTMLInputElement).value)" />
            </label>
            <label class="block">
              <span class="block mb-1">Entry Y</span>
              <input :value="draft.spawn_y ?? ''" type="number" min="0" placeholder="centre" class="w-full" @input="setEntry('spawn_y', ($event.target as HTMLInputElement).value)" />
            </label>
          </div>
          <p class="text-dim mt-2">
            Size changes keep what you have painted: shrinking hides tiles at the edges and growing reveals them again.
            The entry point is where players arrive when an exit does not name a destination; leave it empty to use the centre of the room.
          </p>
          <p v-for="w in entryWarnings" :key="w" class="notice notice-warn mt-2">{{ w }}</p>
        </div>
      </UiPanel>
    </div>

    <div v-if="tab === 'layout'" class="tabpane space-y-2">
      <div class="toolbar">
        <label class="flex items-center gap-2" title="Used by Fill, the eraser and blank cells. The server does not read it.">
          Default tile
          <select v-model="draft.terrain" class="w-56">
            <option value=".">. (floor)</option>
            <option v-for="t in terrains.filter((t) => t.symbol !== '.')" :key="t.symbol" :value="t.symbol">{{ t.symbol }} — {{ t.name }}</option>
          </select>
        </label>
        <span class="divider" />
        <UiButton size="sm" :disabled="!gridWidth || gridHeight >= MAX_SIZE" @click="addRow">Add row</UiButton>
        <UiButton size="sm" :disabled="!gridWidth || !gridHeight" @click="fillAll">Fill</UiButton>
        <NuxtLink to="/entities/terrain" target="_blank" class="btn-link ml-auto">Edit the tile palette</NuxtLink>
      </div>

      <p v-for="issue in storedIssues" :key="issue" class="notice notice-warn">{{ issue }}</p>
      <p v-if="unknownSymbols.length" class="notice notice-warn">
        Not in the tile palette: {{ unknownSymbols.join(' ') }}. In game these fall back to the default floor. Add them on the Terrain palette page.
      </p>
      <p v-if="nonAsciiSymbols.length" class="notice notice-warn">
        Outside plain ASCII: {{ nonAsciiSymbols.join(' ') }}. The server reads a layout one byte at a time, so each of these becomes two to four tiles and shifts the rest of its row.
      </p>
      <p v-if="badPaletteSymbols.length" class="notice notice-warn">
        Tile palette symbols that are not a single plain character: {{ badPaletteSymbols.map((t) => `"${t.symbol}"`).join(' ') }}. The server only reads the first byte of a symbol.
      </p>

      <AdminLayoutPainter
        v-model="layoutModel"
        :terrain="terrains"
        :width="gridWidth"
        :height="gridHeight"
        :default-tile="defaultTile"
        :spawns="painterSpawns"
        :entry-x="draft.spawn_x"
        :entry-y="draft.spawn_y"
        @edit-text="editLayoutText"
      />
    </div>

    <div v-if="tab === 'map'" class="tabpane space-y-2">
      <div class="flex items-center justify-between gap-3 flex-wrap">
        <span>
          You are editing <span class="font-bold">#{{ roomId }}</span>.
          {{ regionRooms.length }} room{{ regionRooms.length === 1 ? '' : 's' }} in {{ regionId }}.
          A "+" makes a new room beside its neighbour and joins the two with exits.
        </span>
        <NuxtLink :to="`/world/regions/${encodeURIComponent(regionId)}/map`" target="_blank" class="btn-link">Full region map</NuxtLink>
      </div>
      <AdminRoomGridMap
        :region-id="regionId"
        :rooms="regionRooms"
        :exits="graphExits"
        :zones="zonesInRegion"
        :terrain="terrains"
        :current-room-id="roomId"
        :busy="creating"
        @create-room="createRoomFrom"
      />
      <div class="grid grid-cols-1 md:grid-cols-2 gap-2">
        <UiPanel title="Exits from this room">
          <ul class="font-mono space-y-0.5">
            <li v-for="e in outgoing" :key="`out-${e.id}`">
              {{ e.direction }} → #{{ e.to_room_id }} {{ roomName(e.to_room_id) }}
              <span v-if="e.is_one_way" class="text-dim">(one-way)</span>
              <span v-if="e.is_portal" class="text-purple">(portal)</span>
            </li>
            <li v-if="!outgoing.length" class="text-dim">None yet.</li>
          </ul>
        </UiPanel>
        <UiPanel title="Exits leading here">
          <ul class="font-mono space-y-0.5">
            <li v-for="e in incoming" :key="`in-${e.id}`">
              #{{ e.from_room_id }} {{ roomName(e.from_room_id) }} — {{ e.direction }}
              <span v-if="e.is_one_way" class="text-dim">(one-way)</span>
            </li>
            <li v-if="!incoming.length" class="text-dim">None yet.</li>
          </ul>
        </UiPanel>
      </div>
    </div>

    <div v-if="tab === 'exits'" class="tabpane space-y-2">
      <div class="toolbar">
        <UiButton size="sm" variant="primary" @click="addExit">Add exit</UiButton>
        <span class="text-dim">When you save, a two-way exit gets its matching return exit in the other room; a one-way exit does not.</span>
      </div>

      <p v-if="exitErrors.length" class="notice notice-error">{{ exitErrors.join('\n') }}</p>

      <div v-if="removedExits.length" class="toolbar">
        <span>Removed:</span>
        <button v-for="(e, i) in removedExits" :key="`undo-${i}`" type="button" class="btn-compact" @click="restoreExit(e)">
          Undo {{ e.direction }} → #{{ e.target }}
        </button>
      </div>

      <div class="sunken">
        <table class="grid-table">
          <thead>
            <tr>
              <th>Direction</th>
              <th>To room</th>
              <th>Arrive at X</th>
              <th>Arrive at Y</th>
              <th>Options</th>
              <th></th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="(e, i) in exits" :key="i">
              <td>
                <select v-model="e.direction" class="font-mono">
                  <option v-for="d in DIRECTIONS" :key="d" :value="d">{{ d }}</option>
                </select>
              </td>
              <td>
                <div class="flex items-center gap-2">
                  <AdminRoomPicker v-model="e.target" :rooms="regionRooms" :exclude-id="roomId" />
                  <span v-if="exitState(e) === 'ok'" class="truncate max-w-56" :title="roomName(exitTargetId(e) ?? 0)">{{ roomName(exitTargetId(e) ?? 0) || 'untitled' }}</span>
                  <span v-else class="text-error whitespace-nowrap">{{ EXIT_PROBLEMS[exitState(e)] }}</span>
                </div>
              </td>
              <td>
                <input :value="e.dest_x" type="number" class="w-16 font-mono" title="-1 uses the other room's entry point"
                  @input="e.dest_x = ($event.target as HTMLInputElement).value === '' ? -1 : toInt(($event.target as HTMLInputElement).value, -1)" />
              </td>
              <td>
                <input :value="e.dest_y" type="number" class="w-16 font-mono" title="-1 uses the other room's entry point"
                  @input="e.dest_y = ($event.target as HTMLInputElement).value === '' ? -1 : toInt(($event.target as HTMLInputElement).value, -1)" />
              </td>
              <td>
                <div class="whitespace-nowrap">
                  <label class="mr-3"><input v-model="e.is_one_way" type="checkbox" />One-way</label>
                  <label class="mr-3"><input v-model="e.is_portal" type="checkbox" />Portal</label>
                  <label><input v-model="e.auto_trigger" type="checkbox" />Automatic</label>
                </div>
                <input v-if="e.is_portal" v-model="e.portal_name" placeholder="Portal name" class="w-40 mt-1" />
              </td>
              <td class="text-right"><button type="button" class="btn-link btn-danger" @click="exits.splice(i, 1)">Remove</button></td>
            </tr>
            <tr v-if="!exits.length">
              <td colspan="6" class="text-dim text-center py-3">No exits yet.</td>
            </tr>
          </tbody>
        </table>
      </div>
      <p class="text-dim">Automatic exits fire as soon as a player steps on them; the others are used by walking in that direction.</p>
    </div>

    <div v-if="tab === 'spawns'" class="tabpane space-y-2">
      <div class="toolbar">
        <UiButton size="sm" variant="primary" @click="addSpawn">Add spawn</UiButton>
        <span class="text-dim">Spawn dots appear on the layout painter and on the map.</span>
      </div>
      <p v-if="spawnErrors.length" class="notice notice-error">{{ spawnErrors.join('\n') }}</p>
      <p v-if="spawnHints.length" class="notice notice-warn">{{ spawnHints.join('\n') }}</p>
      <div class="sunken">
        <table class="grid-table">
          <thead>
            <tr>
              <th>X</th>
              <th>Y</th>
              <th>Type</th>
              <th>Template</th>
              <th>Respawn (s)</th>
              <th>Respawning</th>
              <th>Override (JSON)</th>
              <th></th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="(s, i) in spawns" :key="i">
              <td>
                <input :value="s.x" type="number" min="0" class="w-16 font-mono"
                  @input="s.x = ($event.target as HTMLInputElement).value === '' ? '' : toInt(($event.target as HTMLInputElement).value, '')" />
              </td>
              <td>
                <input :value="s.y" type="number" min="0" class="w-16 font-mono"
                  @input="s.y = ($event.target as HTMLInputElement).value === '' ? '' : toInt(($event.target as HTMLInputElement).value, '')" />
              </td>
              <td>
                <select v-model="s.type">
                  <option v-for="t in SPAWN_TYPES" :key="t" :value="t">{{ t }}</option>
                </select>
              </td>
              <td class="min-w-56"><AdminWikiIdInput v-model="s.template_id" :placeholder="s.type === 'item' ? 'item id' : 'mob id'" /></td>
              <td><input v-model.number="s.respawn_time" type="number" min="0" step="1" class="w-20 font-mono" /></td>
              <td class="text-center"><input v-model="s.is_respawning" type="checkbox" /></td>
              <td class="min-w-64"><textarea v-model="s.override" rows="2" spellcheck="false" class="w-full font-mono" placeholder="{ }"></textarea></td>
              <td class="text-right"><button type="button" class="btn-link btn-danger" @click="spawns.splice(i, 1)">Remove</button></td>
            </tr>
            <tr v-if="!spawns.length">
              <td colspan="8" class="text-dim text-center py-3">No spawns yet.</td>
            </tr>
          </tbody>
        </table>
      </div>
      <p class="text-dim">An override replaces fields of the spawned creature or item for this spawn only, such as its name or strength.</p>
    </div>

    <div v-if="tab === 'scripts'" class="tabpane">
      <UiPanel title="Room scripts">
        <ScriptPicker v-model="scripts" type="room" />
      </UiPanel>
    </div>

    <div v-if="tab === 'advanced'" class="tabpane space-y-2">
      <UiPanel title="Prototype">
        <label class="block">
          <span class="block mb-1">Inherits from room</span>
          <input v-model="parentId" list="room-parents" placeholder="none" class="w-full font-mono" />
          <datalist id="room-parents">
            <option v-for="r in regionRooms" :key="r.room_id" :value="`${regionId}::${r.room_id}`">#{{ r.room_id }} {{ r.name }}</option>
          </datalist>
          <span class="block text-dim mt-1">Keys this room leaves out are taken from that room. Objects merge, everything else is replaced.</span>
        </label>
      </UiPanel>

      <UiPanel v-for="f in JSON_FIELDS" :key="f.key" :title="f.label">
        <textarea v-model="advanced[f.key]" rows="5" spellcheck="false" class="w-full font-mono" :class="advancedErrors[f.key] ? 'is-invalid' : ''" placeholder="{ } — empty removes the key"></textarea>
        <p v-if="advancedErrors[f.key]" class="text-error mt-1">{{ advancedErrors[f.key] }}</p>
        <p v-else class="text-dim mt-1">{{ f.help }}</p>
      </UiPanel>

      <UiPanel title="Raw document">
        <template #actions>
          <UiButton size="sm" @click="openRaw">{{ rawOpen ? 'Regenerate' : 'Edit raw JSON' }}</UiButton>
        </template>
        <template v-if="rawOpen">
          <textarea v-model="rawText" rows="22" spellcheck="false" class="w-full font-mono"></textarea>
          <div class="flex items-center gap-2 mt-2">
            <UiButton size="sm" variant="primary" @click="applyRaw">Apply to the editor</UiButton>
            <UiButton size="sm" @click="rawOpen = false">Cancel</UiButton>
          </div>
          <p v-if="rawError" class="notice notice-error mt-2">{{ rawError }}</p>
        </template>
        <p v-else class="text-dim">Every field of this room as the server stores it. Applied changes still need a save.</p>
      </UiPanel>
    </div>

    <UiConfirmDialog ref="confirmRef" />
  </div>
</template>
