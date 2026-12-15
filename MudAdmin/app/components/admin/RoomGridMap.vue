<script setup lang="ts">
import { computeGraphLayout, type GraphExit, type GraphRoom } from '~/utils/roomGraph'
import AsciiGridPreview from './AsciiGridPreview.vue'
import type { Terrain, SpawnMarker } from './AsciiGridPreview.vue'

interface GridRoom {
  room_id: number
  name: string
  zone_id?: number | null
  width?: number | null
  height?: number | null
  layout?: string[]
  spawns?: SpawnMarker[]
}

interface Cell {
  key: string
  room?: GridRoom
  connect?: Array<{ fromRoomId: number; fromName: string; direction: string; arrow: string }>
}

const props = defineProps<{
  regionId: string
  rooms: GridRoom[]
  exits: GraphExit[]
  zones: Array<{ zone_id: number; name: string }>
  terrain: Terrain[]
  currentRoomId?: number | null
  busy?: boolean
}>()

const emit = defineEmits<{
  'create-room': [fromRoomId: number | null, direction: string | null]
}>()

const CELL_W = 132
const CELL_H = 112
const NEIGHBOURS: Array<[dx: number, dy: number, direction: string, arrow: string]> = [
  [0, -1, 'south', '↓'],
  [0, 1, 'north', '↑'],
  [-1, 0, 'east', '→'],
  [1, 0, 'west', '←'],
]

const graphRooms = computed<GraphRoom[]>(() =>
  props.rooms.map((r) => ({
    room_id: r.room_id,
    name: r.name,
    region_id: props.regionId,
    terrain: null,
    width: r.width ?? null,
    height: r.height ?? null,
  })),
)

const layout = computed(() => computeGraphLayout(graphRooms.value, props.exits))

const roomAt = computed(() => {
  const byId = new Map(props.rooms.map((r) => [r.room_id, r]))
  const m = new Map<string, GridRoom>()
  for (const n of layout.value) {
    const r = byId.get(n.room.room_id)
    if (r) m.set(`${n.x},${n.y}`, r)
  }
  return m
})

const bounds = computed(() => {
  const pts = layout.value.map((n) => ({ x: n.x, y: n.y }))
  if (!pts.length) return { minX: 0, maxX: 0, minY: 0, maxY: 0 }
  return {
    minX: Math.min(...pts.map((p) => p.x)) - 1,
    maxX: Math.max(...pts.map((p) => p.x)) + 1,
    minY: Math.min(...pts.map((p) => p.y)) - 1,
    maxY: Math.max(...pts.map((p) => p.y)) + 1,
  }
})

const gridCols = computed(() => bounds.value.maxX - bounds.value.minX + 1)

const cells = computed<Cell[]>(() => {
  const out: Cell[] = []
  const { minX, maxX, minY, maxY } = bounds.value
  for (let gy = minY; gy <= maxY; gy++) {
    for (let gx = minX; gx <= maxX; gx++) {
      const key = `${gx},${gy}`
      const room = roomAt.value.get(key)
      if (room) {
        out.push({ key, room })
        continue
      }
      const connect: NonNullable<Cell['connect']> = []
      for (const [dx, dy, direction, arrow] of NEIGHBOURS) {
        const n = roomAt.value.get(`${gx + dx},${gy + dy}`)
        if (!n) continue
        connect.push({ fromRoomId: n.room_id, fromName: n.name, direction, arrow })
      }
      out.push(connect.length ? { key, connect } : { key })
    }
  }
  return out
})

function zoneName(zoneId: number | null | undefined): string | null {
  if (!zoneId) return null
  return props.zones.find((z) => z.zone_id === zoneId)?.name ?? `zone ${zoneId}`
}

function previewSize(r: GridRoom): number {
  const rows = r.layout?.length ?? 0
  const cols = (r.layout ?? []).reduce((m, row) => Math.max(m, [...row].length), 0)
  if (!rows || !cols) return 4
  return Math.max(2, Math.min(5, Math.floor(104 / cols), Math.floor(66 / rows)))
}

function roomHref(r: GridRoom): string {
  return `/entities/room/${encodeURIComponent(`${props.regionId}::${r.room_id}`)}`
}
</script>

<template>
  <div class="sunken p-2 overflow-auto">
    <div v-if="!rooms.length" class="flex justify-center py-4">
      <UiButton variant="primary" :disabled="busy" @click="emit('create-room', null, null)">Create the first room</UiButton>
    </div>

    <div
      v-else
      class="grid gap-1 w-max min-w-full"
      :style="{ gridTemplateColumns: `repeat(${gridCols}, ${CELL_W}px)`, gridAutoRows: CELL_H + 'px' }"
    >
      <template v-for="cell in cells" :key="cell.key">
        <NuxtLink
          v-if="cell.room"
          :to="roomHref(cell.room)"
          class="room-tile"
          :class="{ 'is-here': cell.room.room_id === currentRoomId }"
          :title="`#${cell.room.room_id} ${cell.room.name || 'untitled'}`"
        >
          <div class="room-tile-title">
            <span class="font-mono shrink-0">#{{ cell.room.room_id }}</span>
            <span class="truncate">{{ cell.room.name || 'untitled' }}</span>
          </div>
          <div class="flex-1 flex items-center justify-center overflow-hidden p-1">
            <AsciiGridPreview
              v-if="cell.room.layout?.length"
              :layout="cell.room.layout"
              :terrain="terrain"
              :spawns="cell.room.spawns ?? []"
              :cell-size="previewSize(cell.room)"
              :show-coords="false"
            />
            <span v-else class="text-dim">no layout</span>
          </div>
          <div class="room-tile-foot">
            <span class="truncate">{{ zoneName(cell.room.zone_id) || 'no zone' }}</span>
            <span class="font-mono shrink-0">{{ cell.room.width ?? '?' }}×{{ cell.room.height ?? '?' }}</span>
          </div>
        </NuxtLink>

        <div v-else class="map-empty">
          <button
            v-for="c in cell.connect"
            :key="`${cell.key}-${c.fromRoomId}-${c.direction}`"
            type="button"
            class="btn btn-compact font-mono"
            :disabled="busy"
            :title="`New room ${c.direction} of #${c.fromRoomId} ${c.fromName}`"
            @click="emit('create-room', c.fromRoomId, c.direction)"
          >{{ c.arrow }} #{{ c.fromRoomId }}</button>
        </div>
      </template>
    </div>
  </div>
</template>

<style scoped>
.room-tile {
  display: flex;
  flex-direction: column;
  min-width: 0;
  padding: 2px;
  background: var(--face);
  color: var(--ink);
  text-decoration: none;
  box-shadow: var(--raised);
}
.room-tile:hover .room-tile-title > span:last-child {
  text-decoration: underline;
}
.room-tile-title {
  display: flex;
  align-items: baseline;
  gap: 4px;
  height: 18px;
  padding: 2px 3px;
  margin-bottom: 2px;
  font-weight: 700;
  white-space: nowrap;
}
.room-tile.is-here .room-tile-title {
  background: var(--navy);
  color: #ffffff;
}
.room-tile-foot {
  display: flex;
  justify-content: space-between;
  gap: 4px;
  margin-top: 2px;
  color: var(--dim);
  white-space: nowrap;
}
.map-empty {
  display: flex;
  flex-direction: column;
  align-items: stretch;
  justify-content: center;
  gap: 2px;
  padding: 2px;
  border: 1px dashed var(--shadow);
}
</style>
