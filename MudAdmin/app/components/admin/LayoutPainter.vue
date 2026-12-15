<script setup lang="ts">
import { ansiToCss } from '~/utils/ansi'
import AsciiGridPreview from './AsciiGridPreview.vue'
import type { Terrain, SpawnMarker } from './AsciiGridPreview.vue'

const props = withDefaults(defineProps<{
  modelValue: string[]
  terrain: Terrain[]
  width: number
  height: number
  defaultTile?: string
  spawns?: SpawnMarker[]
  entryX?: number | null
  entryY?: number | null
}>(), {
  defaultTile: '.',
  spawns: () => [],
  entryX: null,
  entryY: null,
})

const emit = defineEmits<{
  'update:modelValue': [string[]]
  'edit-text': [string]
}>()

const selectedChar = ref('.')
const cursorX = ref(0)
const cursorY = ref(0)
const isPainting = ref(false)
const eraseMode = ref(false)
const eyedropper = ref(false)
const lastPainted = ref('')
const textOpen = ref(false)
const textValue = ref('')
const textarea = ref<HTMLTextAreaElement | null>(null)
const gridEl = ref<HTMLElement | null>(null)

const palette = computed(() => props.terrain.filter((t) => t.symbol))

const floorTile = computed(() => (
  palette.value.find((t) => t.symbol === props.defaultTile)
  ?? palette.value.find((t) => t.symbol === '.')
  ?? { symbol: props.defaultTile, name: 'floor', color: null }
))

watch(() => props.defaultTile, (tile) => {
  if (selectedChar.value !== '.' || !palette.value.some((t) => t.symbol === '.')) selectedChar.value = tile
}, { immediate: true })

function pickTile(symbol: string) {
  selectedChar.value = symbol
  eyedropper.value = false
  eraseMode.value = false
}

function clampCursor() {
  cursorX.value = Math.max(0, Math.min(Math.max(props.width - 1, 0), cursorX.value))
  cursorY.value = Math.max(0, Math.min(Math.max(props.height - 1, 0), cursorY.value))
}

watch(() => [props.width, props.height], clampCursor)

function getCell(rows: string[], x: number, y: number): string {
  return [...(rows[y] ?? '')][x] ?? ' '
}

function setCell(rows: string[], x: number, y: number, ch: string): string[] {
  const out = rows.map((r) => [...r])
  while (out.length < props.height) out.push([])
  const row = out[y] ?? []
  while (row.length < props.width) row.push('.')
  row[x] = ch
  out[y] = row
  return out.map((r) => r.join(''))
}

function paintAt(x: number, y: number) {
  const ch = eraseMode.value ? props.defaultTile : selectedChar.value
  const key = `${x},${y},${ch}`
  if (key === lastPainted.value) return
  lastPainted.value = key
  emit('update:modelValue', setCell(props.modelValue, x, y, ch))
}

function eyedropAt(x: number, y: number) {
  const ch = getCell(props.modelValue, x, y)
  selectedChar.value = ch === ' ' ? props.defaultTile : ch
  eyedropper.value = false
  eraseMode.value = false
}

function onCellMouseDown(x: number, y: number, e: MouseEvent) {
  cursorX.value = x
  cursorY.value = y
  if (e.button === 2) {
    eraseMode.value = true
    isPainting.value = true
    paintAt(x, y)
    return
  }
  if (e.button !== 0) return
  if (eyedropper.value) {
    eyedropAt(x, y)
    return
  }
  isPainting.value = true
  paintAt(x, y)
}

function onCellMouseEnter(x: number, y: number) {
  cursorX.value = x
  cursorY.value = y
  if (isPainting.value) paintAt(x, y)
}

function onMouseUp() {
  isPainting.value = false
  lastPainted.value = ''
}

function isTypingTarget(e: KeyboardEvent) {
  const el = e.target as HTMLElement | null
  return !!el && (el.tagName === 'INPUT' || el.tagName === 'TEXTAREA' || el.tagName === 'SELECT' || el.tagName === 'BUTTON' || el.isContentEditable)
}

function onKeydown(e: KeyboardEvent) {
  if (isTypingTarget(e) || e.ctrlKey || e.metaKey || e.altKey) return

  if (e.key === 'Escape') {
    eyedropper.value = false
    eraseMode.value = false
    return
  }
  if (e.key === 'i' || e.key === 'I') {
    eyedropper.value = !eyedropper.value
    return
  }
  if (e.key === '[') {
    eraseMode.value = false
    return
  }
  if (e.key === ']') {
    eraseMode.value = true
    return
  }
  if (e.key === ' ') {
    e.preventDefault()
    pickTile(props.defaultTile)
    return
  }

  let dx = 0
  let dy = 0
  if (e.key === 'ArrowLeft' || e.key === 'a' || e.key === 'A') dx = -1
  else if (e.key === 'ArrowRight' || e.key === 'd' || e.key === 'D') dx = 1
  else if (e.key === 'ArrowUp' || e.key === 'w' || e.key === 'W') dy = -1
  else if (e.key === 'ArrowDown' || e.key === 's' || e.key === 'S') dy = 1
  if (dx !== 0 || dy !== 0) {
    e.preventDefault()
    cursorX.value = Math.max(0, Math.min(Math.max(props.width - 1, 0), cursorX.value + dx))
    cursorY.value = Math.max(0, Math.min(Math.max(props.height - 1, 0), cursorY.value + dy))
    if (e.shiftKey) paintAt(cursorX.value, cursorY.value)
    nextTick(() => gridEl.value?.querySelector('.is-cursor')?.scrollIntoView({ block: 'nearest', inline: 'nearest' }))
    return
  }

  const tile = palette.value.find((t) => t.symbol === e.key)
  if (tile) {
    pickTile(tile.symbol)
    return
  }
  if (e.key === '.') {
    pickTile('.')
  }
}

onMounted(() => window.addEventListener('mouseup', onMouseUp))
onBeforeUnmount(() => window.removeEventListener('mouseup', onMouseUp))

watch(textOpen, (open) => {
  if (open) textValue.value = props.modelValue.join('\n')
})

watch(() => props.modelValue, (rows) => {
  if (document.activeElement !== textarea.value) textValue.value = rows.join('\n')
})

function onTextInput(e: Event) {
  const value = (e.target as HTMLTextAreaElement).value
  textValue.value = value
  emit('edit-text', value)
}

const cursorColLabel = computed(() => String.fromCharCode(65 + (cursorX.value % 26)))

const currentCell = computed(() => getCell(props.modelValue, cursorX.value, cursorY.value))
const currentTile = computed(() => {
  const ch = currentCell.value
  if (ch === ' ' || ch === props.defaultTile) return floorTile.value
  return palette.value.find((t) => t.symbol === ch) ?? { symbol: ch, name: 'not in the tile palette', color: null }
})

const hasGrid = computed(() => props.width > 0 && props.height > 0)
</script>

<template>
  <div class="space-y-2" @keydown="onKeydown" @contextmenu.prevent>
    <div class="toolbar">
      <button
        v-for="t in palette"
        :key="t.symbol"
        type="button"
        class="tile-chip"
        :class="{ 'is-toggled': !eraseMode && selectedChar === t.symbol }"
        :style="{ color: ansiToCss(t.color) }"
        :title="`${t.symbol} — ${t.name}`"
        @click="pickTile(t.symbol)"
      >{{ t.symbol }}</button>
      <span class="divider" />
      <button
        type="button"
        class="btn-compact"
        :class="{ 'is-toggled': eraseMode }"
        :title="`Eraser (]): paints the default tile ${defaultTile}`"
        @click="eraseMode = !eraseMode; eyedropper = false"
      >Eraser</button>
      <button
        type="button"
        class="btn-compact"
        :class="{ 'is-toggled': eyedropper }"
        title="Eyedropper (I): click a cell to pick up its tile"
        @click="eyedropper = !eyedropper"
      >Eyedropper</button>
      <button type="button" class="btn-compact ml-auto" @click="textOpen = !textOpen">
        {{ textOpen ? 'Hide text editor' : 'Edit as text' }}
      </button>
    </div>

    <div class="text-dim flex items-center gap-2 flex-wrap">
      <span>
        Cursor <span class="font-mono">{{ cursorColLabel }}{{ cursorY + 1 }}</span> ·
        <span class="font-mono" :style="{ color: ansiToCss(currentTile.color) }">{{ currentTile.symbol }}</span>
        {{ currentTile.name }}
      </span>
      <span class="divider" />
      <span>
        <kbd>click</kbd> paint · <kbd>right-click</kbd> erase · <kbd>WASD</kbd>/<kbd>arrows</kbd> move ·
        <kbd>Shift</kbd>+move paint · <kbd>I</kbd> eyedropper · <kbd>[</kbd>/<kbd>]</kbd> paint/erase
      </span>
    </div>

    <div v-if="hasGrid" ref="gridEl" class="overflow-auto max-h-[70vh]" tabindex="0" aria-label="Room layout grid">
      <AsciiGridPreview
        :layout="modelValue"
        :terrain="terrain"
        :spawns="spawns"
        :cell-size="28"
        interactive
        :cursor-x="cursorX"
        :cursor-y="cursorY"
        :cursor-active="true"
        :entry-x="entryX"
        :entry-y="entryY"
        @cell-click="(x, y, e) => onCellMouseDown(x, y, e as MouseEvent)"
        @cell-enter="(x, y) => onCellMouseEnter(x, y)"
      />
    </div>
    <p v-else class="notice">Set a width and height on the Identity tab to start painting.</p>

    <div v-if="textOpen" class="space-y-1">
      <textarea
        ref="textarea"
        v-model="textValue"
        :rows="Math.max(height, 3)"
        class="w-full font-mono"
        style="letter-spacing: 0.5em"
        spellcheck="false"
        @input="onTextInput"
      ></textarea>
      <p class="text-dim">
        One row of the room per line. Spaces and missing characters become "{{ defaultTile }}".
        Typing past the right edge or below the last row makes the room bigger; shrinking it later hides those tiles until it grows again.
      </p>
    </div>
  </div>
</template>
