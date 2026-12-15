<script setup lang="ts">
interface PickerRoom {
  room_id: number
  name: string
}

const props = withDefaults(defineProps<{
  modelValue: string
  rooms: PickerRoom[]
  excludeId?: number | null
  placeholder?: string
}>(), {
  excludeId: null,
  placeholder: '#',
})

const emit = defineEmits<{ 'update:modelValue': [string] }>()

const open = ref(false)
const index = ref(0)

const matches = computed(() => {
  const q = props.modelValue.trim().toLowerCase()
  const pool = props.rooms.filter((r) => r.room_id !== props.excludeId)
  if (!q) return pool
  const byId = pool.filter((r) => String(r.room_id).startsWith(q))
  const byName = pool.filter((r) => !byId.includes(r) && r.name.toLowerCase().includes(q))
  return [...byId, ...byName]
})

const shown = computed(() => matches.value.slice(0, 12))
const hiddenCount = computed(() => matches.value.length - shown.value.length)

function onInput(e: Event) {
  emit('update:modelValue', (e.target as HTMLInputElement).value)
  open.value = true
  index.value = 0
}

function pick(room: PickerRoom) {
  emit('update:modelValue', String(room.room_id))
  open.value = false
}

function onKeydown(e: KeyboardEvent) {
  if (e.key === 'Escape') {
    open.value = false
    return
  }
  if (!open.value) {
    open.value = true
    return
  }
  if (e.key === 'ArrowDown') {
    e.preventDefault()
    index.value = Math.min(index.value + 1, Math.max(shown.value.length - 1, 0))
  } else if (e.key === 'ArrowUp') {
    e.preventDefault()
    index.value = Math.max(index.value - 1, 0)
  } else if ((e.key === 'Enter' || e.key === 'Tab') && shown.value[index.value]) {
    e.preventDefault()
    pick(shown.value[index.value]!)
  }
}

function onBlur() {
  setTimeout(() => { open.value = false }, 120)
}
</script>

<template>
  <div class="relative">
    <input
      :value="modelValue"
      class="w-24 font-mono"
      :placeholder="placeholder"
      autocomplete="off"
      spellcheck="false"
      @input="onInput"
      @focus="open = true; index = 0"
      @blur="onBlur"
      @keydown="onKeydown"
    />
    <div v-if="open" class="menu absolute left-0 top-full z-40 mt-px min-w-56 max-h-64 overflow-auto">
      <button
        v-for="(r, i) in shown"
        :key="r.room_id"
        type="button"
        class="menu-item font-mono whitespace-nowrap"
        :class="i === index ? 'is-active' : ''"
        @mousedown.prevent="pick(r)"
        @mouseenter="index = i"
      >
        <span class="text-dim">#{{ r.room_id }}</span>
        <span class="ml-2">{{ r.name || 'untitled' }}</span>
      </button>
      <div v-if="!shown.length" class="px-3 py-1 text-dim">No room matches.</div>
      <div v-else-if="hiddenCount > 0" class="px-3 py-1 text-dim">… {{ hiddenCount }} more. Type more of the number or name.</div>
    </div>
  </div>
</template>
