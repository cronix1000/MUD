<script setup lang="ts">
import { ansiToCss } from '~/utils/ansi'
import { spawnColor } from '~/utils/spawn'

export interface Terrain {
  symbol: string
  name: string
  color: string | null
  blocks_move?: number | null
  blocks_sight?: number | null
  move_cost?: number | null
}

export interface SpawnMarker {
  x: number
  y: number
  type: string
  template_id?: string | null
}

interface PaletteEntry {
  name: string
  css: string
  blocks_move: boolean
  blocks_sight: boolean
  move_cost: number
}

const props = withDefaults(defineProps<{
  layout: string[]
  terrain: Terrain[]
  spawns?: SpawnMarker[]
  cellSize?: number
  showCoords?: boolean
  interactive?: boolean
  cursorX?: number
  cursorY?: number
  cursorActive?: boolean
  entryX?: number | null
  entryY?: number | null
}>(), {
  spawns: () => [],
  cellSize: 28,
  showCoords: true,
  interactive: false,
  cursorX: 0,
  cursorY: 0,
  cursorActive: false,
  entryX: null,
  entryY: null,
})

const emit = defineEmits<{
  'cell-click': [x: number, y: number, event: MouseEvent]
  'cell-enter': [x: number, y: number]
}>()

const palette = computed<Map<string, PaletteEntry>>(() => {
  const m = new Map<string, PaletteEntry>()
  for (const t of props.terrain) {
    if (!t.symbol) continue
    m.set(t.symbol, {
      name: t.name,
      css: ansiToCss(t.color),
      blocks_move: !!t.blocks_move,
      blocks_sight: !!t.blocks_sight,
      move_cost: Number(t.move_cost ?? 1),
    })
  }
  return m
})

const spawnAt = computed<Map<string, SpawnMarker>>(() => {
  const m = new Map<string, SpawnMarker>()
  for (const s of props.spawns) {
    if (s.x < 0 || s.y < 0) continue
    if (!m.has(`${s.x},${s.y}`)) m.set(`${s.x},${s.y}`, s)
  }
  return m
})

function lookup(ch: string): PaletteEntry | null {
  return palette.value.get(ch === ' ' ? '.' : ch) ?? null
}

function cellStyle(ch: string, cursor: boolean): Record<string, string> {
  const p = lookup(ch)
  const style: Record<string, string> = { background: '#1a1a1a', color: p ? p.css : '#ef4444' }
  if (!p && ch !== ' ') style.boxShadow = 'inset 0 0 0 1px #ef4444'
  if (cursor) {
    style.outline = '2px solid #ffffff'
    style.outlineOffset = '-2px'
    style.zIndex = '1'
  }
  return style
}

function titleFor(ch: string): string {
  const p = lookup(ch)
  if (p) {
    const flags: string[] = []
    if (p.blocks_move) flags.push('blocks movement')
    if (p.blocks_sight) flags.push('blocks sight')
    return `${ch === ' ' ? '.' : ch} — ${p.name}${flags.length ? ` · ${flags.join(', ')}` : ` · move cost ${p.move_cost}`}`
  }
  if (ch === ' ') return '(space) — read as the "." floor'
  return `${ch} — not in the tile palette; read as the "." floor`
}

function colLabel(x: number): string {
  return String.fromCharCode(65 + (x % 26))
}

const maxCols = computed(() => props.layout.reduce((m, r) => Math.max(m, [...r].length), 0))

function isCursor(x: number, y: number) {
  return props.cursorActive && x === props.cursorX && y === props.cursorY
}

function isEntry(x: number, y: number) {
  return props.entryX !== null && props.entryY !== null && x === props.entryX && y === props.entryY
}
</script>

<template>
  <div class="term inline-block font-mono leading-none p-2">
    <div v-if="showCoords" class="flex items-center gap-0.5">
      <div class="w-6 h-6 mr-1"></div>
      <div
        v-for="x in maxCols"
        :key="`col-${x}`"
        class="flex items-center justify-center term-dim"
        :class="cursorActive && x - 1 === cursorX ? 'term-cursor-label' : ''"
        :style="{ width: cellSize + 'px', height: '24px' }"
      >{{ colLabel(x - 1) }}</div>
    </div>
    <div v-for="(row, y) in layout" :key="y" class="flex items-center gap-0.5">
      <div
        v-if="showCoords"
        class="w-6 h-6 flex items-center justify-center mr-1 term-dim"
        :class="cursorActive && y === cursorY ? 'term-cursor-label' : ''"
      >{{ y + 1 }}</div>
      <template v-for="(ch, x) in [...row]" :key="`${y}-${x}`">
        <div
          class="relative flex items-center justify-center select-none overflow-hidden"
          :class="[interactive ? 'cursor-crosshair' : '', isCursor(x, y) ? 'is-cursor' : '']"
          :style="{ width: cellSize + 'px', height: cellSize + 'px', ...cellStyle(ch, isCursor(x, y)) }"
          :title="titleFor(ch)"
          :aria-label="`${x},${y} ${lookup(ch)?.name ?? 'floor'}`"
          @mousedown="interactive && emit('cell-click', x, y, $event)"
          @mouseenter="interactive && emit('cell-enter', x, y)"
        >
          <span>{{ ch === ' ' ? '·' : ch }}</span>
          <div
            v-if="isEntry(x, y)"
            class="absolute inset-0.5 border border-dashed border-white pointer-events-none"
            title="Entry point: where players arrive"
          ></div>
          <div
            v-if="spawnAt.get(`${x},${y}`)"
            class="absolute top-0 right-0 w-2.5 h-2.5 pointer-events-none"
            :style="{ background: spawnColor(spawnAt.get(`${x},${y}`)!.type), outline: '1px solid #000000' }"
            :title="`${spawnAt.get(`${x},${y}`)!.type} · ${spawnAt.get(`${x},${y}`)!.template_id || '?'} · (${x},${y})`"
          ></div>
        </div>
      </template>
    </div>
  </div>
</template>
