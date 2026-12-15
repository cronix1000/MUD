<script setup lang="ts">
import { computeGraphLayout, computeGraphViewBox, graphEdges, type GraphExit, type GraphRoom, type GraphNodePos } from '~/utils/roomGraph'
import type { ConfirmOptions } from '~/components/ui/UiConfirmDialog.vue'
import type { SpawnMarker, Terrain } from '~/components/admin/AsciiGridPreview.vue'

definePageMeta({ layout: 'admin' })

type Room = GraphRoom & {
  zone_id?: number | null
  layout?: string[]
  spawns?: SpawnMarker[]
}

const route = useRoute()
const regionId = computed(() => {
  const raw = String(route.params.composite)
  try {
    return decodeURIComponent(raw)
  } catch {
    return raw
  }
})

const { data, refresh } = await useFetch<{ rooms: Room[]; exits: GraphExit[] }>(
  () => `/api/rooms/graph?region_id=${encodeURIComponent(regionId.value)}`,
)
const { data: zonesData } = await useFetch<{ rows: Array<{ doc: Record<string, unknown> }> }>(
  () => '/api/entities/zone',
  { query: { limit: 500 } },
)
const { data: terrainsData } = await useFetch<{ rows: Array<{ entity_id: string; doc: Record<string, unknown> }> }>(
  () => '/api/entities/terrain',
  { query: { limit: 500 } },
)

const zones = computed(() =>
  (zonesData.value?.rows ?? [])
    .filter((z) => String(z.doc.region_id ?? '') === regionId.value)
    .map((z) => ({ zone_id: Number(z.doc.zone_id ?? 0), name: String(z.doc.name ?? '') }))
    .sort((a, b) => a.zone_id - b.zone_id),
)

const terrains = computed<Terrain[]>(() =>
  (terrainsData.value?.rows ?? []).map((r) => ({
    symbol: String(r.doc.symbol ?? r.entity_id),
    name: String(r.doc.name ?? ''),
    color: r.doc.color == null ? null : String(r.doc.color),
    blocks_move: r.doc.blocks_move == null ? null : Number(r.doc.blocks_move),
    blocks_sight: r.doc.blocks_sight == null ? null : Number(r.doc.blocks_sight),
    move_cost: r.doc.move_cost == null ? null : Number(r.doc.move_cost),
  })),
)

useStatusText(() => (data.value ? `${data.value.rooms.length} rooms, ${data.value.exits.length} exits` : 'Loading…'))

const confirmRef = ref<{ ask: (opts: ConfirmOptions) => Promise<boolean> } | null>(null)
const { creating, createRoom } = useCreateRoom((opts) => confirmRef.value?.ask(opts) ?? Promise.resolve(false))

async function onCreate(fromRoomId: number | null, direction: string | null) {
  const newId = await createRoom({ regionId: regionId.value, fromRoomId, direction })
  if (newId !== null) await refresh()
}

function escapeXml(text: string) {
  return text.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;')
}

function exportSvg() {
  const rooms = data.value?.rooms ?? []
  if (!rooms.length) return
  const nodes = computeGraphLayout(rooms, data.value?.exits ?? [])
  const NODE_W = 140
  const NODE_H = 60
  const PAD = 20
  const box = computeGraphViewBox(nodes, NODE_W, NODE_H, PAD)
  const centre = (n: GraphNodePos) => ({
    x: box.ox + (n.x + 0.5) * NODE_W,
    y: box.oy + (n.y + 0.5) * NODE_H,
  })
  const parts: string[] = [
    `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${box.width} ${box.height}" width="${box.width}" height="${box.height}" font-family="Tahoma, sans-serif" font-size="11">`,
    `<rect width="100%" height="100%" fill="#ffffff"/>`,
  ]

  for (const { e, from, to } of graphEdges(nodes, data.value?.exits ?? [])) {
    const a = centre(from)
    const b = centre(to)
    const dx = Math.sign(to.x - from.x)
    const dy = Math.sign(to.y - from.y)
    const start = { x: a.x + dx * (NODE_W / 2), y: a.y + dy * (NODE_H / 2) }
    const end = { x: b.x - dx * (NODE_W / 2), y: b.y - dy * (NODE_H / 2) }
    const len = Math.hypot(end.x - start.x, end.y - start.y) || 1
    const ux = (end.x - start.x) / len
    const uy = (end.y - start.y) / len
    const tip = end
    parts.push(`<line x1="${start.x.toFixed(1)}" y1="${start.y.toFixed(1)}" x2="${tip.x.toFixed(1)}" y2="${tip.y.toFixed(1)}" stroke="${e.is_portal ? '#800080' : '#000000'}" stroke-width="1"${e.is_one_way ? ' stroke-dasharray="4 3"' : ''}/>`)
    parts.push(`<polygon points="${tip.x.toFixed(1)},${tip.y.toFixed(1)} ${(tip.x - ux * 7 - uy * 3.5).toFixed(1)},${(tip.y - uy * 7 + ux * 3.5).toFixed(1)} ${(tip.x - ux * 7 + uy * 3.5).toFixed(1)},${(tip.y - uy * 7 - ux * 3.5).toFixed(1)}" fill="${e.is_portal ? '#800080' : '#000000'}"/>`)
  }

  for (const n of nodes) {
    const x = box.ox + n.x * NODE_W + 4
    const y = box.oy + n.y * NODE_H + 4
    const w = NODE_W - 8
    const h = NODE_H - 8
    const name = n.room.name.length > 18 ? `${n.room.name.slice(0, 17)}…` : n.room.name
    parts.push(`<g><rect x="${x}" y="${y}" width="${w}" height="${h}" fill="#c0c0c0" stroke="#808080"/>`)
    parts.push(`<path d="M${x + 1} ${y + h - 1} h${w - 2} v${-(h - 2)}" fill="none" stroke="#ffffff"/>`)
    parts.push(`<text x="${x + w / 2}" y="${y + 22}" text-anchor="middle" fill="#000000" font-weight="700">${escapeXml(`#${n.room.room_id} ${name}`)}</text>`)
    parts.push(`<text x="${x + w / 2}" y="${y + 38}" text-anchor="middle" fill="#404040">${n.room.width ?? '?'}×${n.room.height ?? '?'}</text></g>`)
  }
  parts.push('</svg>')

  const url = URL.createObjectURL(new Blob([parts.join('\n')], { type: 'image/svg+xml' }))
  const a = document.createElement('a')
  a.href = url
  a.download = `${regionId.value}-map.svg`
  a.click()
  URL.revokeObjectURL(url)
}
</script>

<template>
  <div class="space-y-2">
    <div class="toolbar">
      <UiButton size="sm" @click="navigateTo('/world/regions')">◄ Regions</UiButton>
      <span class="divider" />
      <span class="font-bold font-mono">{{ regionId }}</span>
      <span class="text-dim">{{ data?.rooms.length ?? 0 }} rooms · {{ data?.exits.length ?? 0 }} exits</span>
      <span class="flex-1"></span>
      <UiButton size="sm" :disabled="!data?.rooms.length" @click="exportSvg">Export SVG</UiButton>
    </div>

    <AdminRoomGridMap
      :region-id="regionId"
      :rooms="data?.rooms ?? []"
      :exits="data?.exits ?? []"
      :zones="zones"
      :terrain="terrains"
      :busy="creating"
      @create-room="onCreate"
    />

    <p class="text-dim">
      Click a room to open it. A "+" button makes a new room in that empty cell, in the shown direction of the numbered room, and joins the two with exits.
    </p>

    <UiConfirmDialog ref="confirmRef" />
  </div>
</template>
