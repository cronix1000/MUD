<script setup lang="ts">
import { computed, ref } from 'vue'

const props = withDefaults(defineProps<{
  modelValue: string
  placeholder?: string
}>(), {
  placeholder: '',
})

const emit = defineEmits<{ 'update:modelValue': [string] }>()

const open = ref(false)
const filter = ref('')

interface GlyphCategory {
  label: string
  glyphs: string[]
}

const CATEGORIES: GlyphCategory[] = [
  {
    label: 'Trees & Flora',
    glyphs: ['T', 'Ŧ', 'Ⱦ', 'Ψ', 'ψ', '♣', '♠', '☘', '❀', '❁', '❃', '❉', '❋', '✿', '✾', '❦', '❧', '¥', 'ϣ', 'Ҷ', 'Ҭ', 'Ҩ'],
  },
  {
    label: 'Ore & Gems',
    glyphs: ['◆', '◇', '◈', '◉', '◍', '◎', '⊙', '⊚', '⊛', '▣', '▤', '▥', '▦', '▧', '▨', '▩', '⬩', '⬒', '⬓', '✦', '✧', '❖', '⁂', '¤', '$'],
  },
  {
    label: 'Water & Weather',
    glyphs: ['~', '≈', '≅', '≋', '≡', '☀', '☁', '☂', '☃', '❄', '❅', '❆', '♒', '♓', '⛄', '⚡'],
  },
  {
    label: 'Runes',
    glyphs: ['ᚠ', 'ᚢ', 'ᚦ', 'ᚨ', 'ᚱ', 'ᚲ', 'ᚷ', 'ᚹ', 'ᚺ', 'ᚾ', 'ᛁ', 'ᛃ', 'ᛇ', 'ᛈ', 'ᛉ', 'ᛊ', 'ᛏ', 'ᛒ', 'ᛖ', 'ᛗ', 'ᛚ', 'ᛜ', 'ᛞ', 'ᛟ', '᛬', '᛭'],
  },
  {
    label: 'Blocks & Bars',
    glyphs: ['█', '▓', '▒', '░', '▄', '▀', '▌', '▐', '■', '□', '▪', '▫', '▬', '▮', '▯', '┼', '╬', '╫', '╪'],
  },
  {
    label: 'Circles & Sigils',
    glyphs: ['○', '●', '◎', '⊙', '⊚', '⊛', '⊜', '⊝', '⊘', '⊗', '✪', '✫', '✬', '✭', '✮', '✯', '✺', '❂', '❊', '⚛', '☯', '⚚', '⚕', '✡'],
  },
  {
    label: 'Arrows & Tools',
    glyphs: ['↑', '↓', '←', '→', '↔', '↕', '⇑', '⇓', '⇐', '⇒', '⛏', '⚒', '⚔', '⚓', '⚗', '⚑', '⌂', '⌐', '¬', '∞', '∆'],
  },
  {
    label: 'Alchemy & Stars',
    glyphs: ['☿', '♁', '♀', '♂', '♃', '♄', '♆', '♇', '★', '☆', '☄', '☾', '☽', '✶', '✷', '✸', '✹', '†', '‡', '§', '¶', '∴', '∵', '∎', '⌘'],
  },
]

const selected = computed(() => Array.from(props.modelValue ?? ''))

const selectedBytes = computed(() => new TextEncoder().encode(props.modelValue ?? '').length)

const likelyWide = computed(() => selected.value.some(isWideGlyph))

const filteredCategories = computed<GlyphCategory[]>(() => {
  const q = filter.value.trim().toLowerCase()
  if (!q) return CATEGORIES
  const nameHit = CATEGORIES.filter((c) => c.label.toLowerCase().includes(q))
  if (nameHit.length) return nameHit
  return [{ label: 'Matching glyphs', glyphs: CATEGORIES.flatMap((c) => c.glyphs).filter((g) => g.toLowerCase().includes(q)) }]
})

function pick(g: string) {
  emit('update:modelValue', g)
  open.value = false
  filter.value = ''
}

function onInput(e: Event) {
  const v = (e.target as HTMLInputElement).value
  emit('update:modelValue', Array.from(v)[0] ?? '')
}

function toggle() {
  open.value = !open.value
  if (!open.value) filter.value = ''
}
</script>

<template>
  <div class="relative">
    <div class="flex items-center gap-2">
      <span
        class="w-8 h-8 inline-flex items-center justify-center font-mono flex-shrink-0"
        :class="{ 'text-dim': !modelValue }"
      >{{ modelValue || '·' }}</span>
      <input
        :value="modelValue"
        :placeholder="placeholder"
        class="flex-1 font-mono"
        @input="onInput"
      />
      <button
        type="button"
        class="font-mono flex-shrink-0"
        @click="toggle"
      >☰ glyph</button>
    </div>

    <p v-if="selected.length > 1" class="text-warn mt-1">
      {{ selected.length }} characters — only the first is stored
    </p>
    <p v-else-if="likelyWide" class="text-warn mt-1">
      Likely renders 2 cells wide in the terminal — map rows will misalign
    </p>
    <p v-else-if="selectedBytes > 1" class="text-dim mt-1">{{ selectedBytes }} UTF-8 bytes — fine, renders as 1 cell</p>

    <div
      v-if="open"
      class="absolute z-50 mt-1 w-[28rem] max-w-[80vw] max-h-80 overflow-y-auto p-3 panel"
    >
      <div class="flex items-center gap-2 mb-2">
        <input
          v-model="filter"
          type="text"
          placeholder="filter glyphs or category…"
          class="flex-1"
        />
        <button
          type="button"
          class=""
          @click="open = false"
        >close</button>
      </div>

      <div v-for="cat in filteredCategories" :key="cat.label" class="mb-3">
        <p class="text-dim mb-1">{{ cat.label }}</p>
        <div class="flex flex-wrap gap-1">
          <button
            v-for="g in cat.glyphs"
            :key="g"
            type="button"
            class="w-8 h-8 inline-flex items-center justify-center font-mono"
            :class="g === modelValue ? 'border-navy is-active' : 'border-shadow'"
            :title="`U+${(g.codePointAt(0) ?? 0).toString(16).toUpperCase().padStart(4, '0')}`"
            @click="pick(g)"
          >{{ g }}</button>
        </div>
      </div>
    </div>
  </div>
</template>
