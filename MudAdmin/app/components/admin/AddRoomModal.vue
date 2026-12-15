<script setup lang="ts">
const props = defineProps<{
  regionId?: string
  regionName?: string
}>()

const emit = defineEmits<{
  (e: 'created', room: { region_id: string; room_id: number; name: string }): void
  (e: 'close'): void
}>()

interface RegionRow {
  id: string
  name: string | null
}

const toast = useToast()

const open = ref(true)

const regionsData = ref<RegionRow[]>([])
const regionsLoaded = ref(false)

const selectedRegionId = ref<string>(props.regionId ?? '')

watch(
  () => props.regionId,
  (val) => {
    if (val) selectedRegionId.value = val
  },
)

onMounted(async () => {
  try {
    const res = await $fetch<{ rows: Array<{ entity_id: string; doc: { name?: string } }> }>('/api/entities/region', { query: { limit: 500 } })
    regionsData.value = (res.rows ?? []).map((r) => ({ id: r.entity_id, name: String(r.doc.name ?? '') }))
  } catch {
    regionsData.value = []
  } finally {
    regionsLoaded.value = true
    if (!selectedRegionId.value && regionsData.value.length) {
      selectedRegionId.value = regionsData.value[0]!.id
    }
  }
})

const selectedRegionName = computed<string | null>(() => {
  const r = regionsData.value.find((x) => x.id === selectedRegionId.value)
  return r?.name ?? null
})

const showDropdown = computed(() => !props.regionId)

const dialogTitle = computed(() =>
  showDropdown.value
    ? 'Add room'
    : `Add room to ${props.regionId}${props.regionName ? ' — ' + props.regionName : ''}`,
)

const name = ref('')
const description = ref('')
const terrain = ref('')
const width = ref<number>(10)
const height = ref<number>(8)
const layoutJson = ref<string>('[]')
const creating = ref(false)
const error = ref<string | null>(null)
const assignedRoomId = ref<number | null>(null)
const assignedRoomKey = computed(() =>
  assignedRoomId.value !== null && selectedRegionId.value
    ? encodeURIComponent(`${selectedRegionId.value}::${assignedRoomId.value}`)
    : null,
)

function close() {
  open.value = false
  emit('close')
}

async function submit() {
  if (!selectedRegionId.value) {
    error.value = 'Pick a region first.'
    return
  }
  if (!name.value.trim()) {
    error.value = 'Name is required'
    return
  }
  try {
    creating.value = true
    error.value = null
    assignedRoomId.value = null
    const suggested = await $fetch<{ suggested_room_id: number }>(
      '/api/rooms/next-free-id',
      { query: { region_id: selectedRegionId.value } },
    )
    const newId = Number(suggested.suggested_room_id)
    if (!Number.isSafeInteger(newId) || newId <= 0) {
      throw new Error('Could not determine the next free room id')
    }
    await $fetch('/api/entities/room', {
      method: 'POST',
      body: {
        id: `${selectedRegionId.value}::${newId}`,
        doc: {
          region_id: selectedRegionId.value,
          room_id: newId,
          name: name.value.trim(),
          description: description.value || '',
          width: width.value,
          height: height.value,
          layout: JSON.parse(layoutJson.value),
          spawn_x: 0,
          spawn_y: 0,
          zone_id: 0,
          scripts: {},
          exits: {},
          spawns: [],
        },
      },
    })
    assignedRoomId.value = newId
    emit('created', { region_id: selectedRegionId.value, room_id: newId, name: name.value.trim() })
  } catch (e: unknown) {
    const err = e as {
      statusCode?: number
      statusMessage?: string
      message?: string
      data?: { statusMessage?: string; data?: { hint?: string } }
    }
    if (err?.statusCode === 409) {
      error.value = err.data?.data?.hint ?? 'That room already exists.'
    } else {
      error.value = err.data?.statusMessage ?? err.statusMessage ?? err.message ?? 'Create failed'
    }
    toast.error(error.value)
  } finally {
    creating.value = false
  }
}

function fillSampleLayout() {
  const w = width.value
  const h = height.value
  const grid = Array.from({ length: h }, () => '.'.repeat(w))
  layoutJson.value = JSON.stringify(grid, null, 0)
}

function createAnother() {
  assignedRoomId.value = null
  name.value = ''
  description.value = ''
  terrain.value = ''
  width.value = 10
  height.value = 8
  layoutJson.value = '[]'
  error.value = null
}
</script>

<template>
  <UiDialog v-if="open" :title="dialogTitle" width="640px" icon="map" @close="close">
    <div class="dialog-body flex-col max-h-[60vh] overflow-y-auto">
      <p v-if="error" class="notice notice-error">{{ error }}</p>

      <template v-if="assignedRoomId !== null">
        <p class="notice notice-ok">
          Created room #{{ assignedRoomId }}{{ name ? ' — ' + name : '' }}{{ selectedRegionName ? ' — ' + selectedRegionName : '' }}
        </p>
        <div class="flex items-center gap-3">
          <NuxtLink v-if="assignedRoomKey" :to="`/world_rooms/${assignedRoomKey}`" class="text-link">Open in editor</NuxtLink>
          <button type="button" class="btn-link" @click="createAnother">Add another</button>
        </div>
      </template>

      <template v-else>
        <label v-if="showDropdown" class="block">
          <span class="block mb-1">Region <span class="text-error">*</span></span>
          <select v-model="selectedRegionId" class="w-full">
            <option v-if="!regionsLoaded" value="">(loading…)</option>
            <option v-else-if="!regionsData.length" value="">— no regions yet —</option>
            <option v-for="r in regionsData" :key="r.id" :value="r.id">
              {{ r.id }}{{ r.name ? ' — ' + r.name : '' }}
            </option>
          </select>
        </label>

        <label class="block">
          <span class="block mb-1">Name <span class="text-error">*</span></span>
          <input v-model="name" class="w-full" />
        </label>

        <p class="text-dim">
          Room Id will be assigned automatically (next free id for this region from
          <span class="font-mono">world.entities</span>).
        </p>

        <label class="block">
          <span class="block mb-1">Description</span>
          <textarea v-model="description" rows="2" class="w-full"></textarea>
        </label>

        <div class="grid grid-cols-3 gap-3">
          <label class="block">
            <span class="block mb-1">Terrain</span>
            <input v-model="terrain" placeholder="e.g. grass" class="w-full" />
          </label>
          <label class="block">
            <span class="block mb-1">Width</span>
            <input v-model.number="width" type="number" min="1" max="200" class="w-full" />
          </label>
          <label class="block">
            <span class="block mb-1">Height</span>
            <input v-model.number="height" type="number" min="1" max="200" class="w-full" />
          </label>
        </div>

        <div>
          <div class="flex items-center justify-between mb-1">
            <span class="block">Layout JSON (array of <span class="font-mono">{{ width }}</span> char rows, {{ height }} rows)</span>
            <button type="button" class="btn-link" @click="fillSampleLayout">Fill blank</button>
          </div>
          <textarea
            v-model="layoutJson"
            rows="6"
            class="w-full font-mono"
            spellcheck="false"
          ></textarea>
        </div>
      </template>
    </div>

    <div class="dialog-actions">
      <UiButton @click="close">{{ assignedRoomId !== null ? 'Done' : 'Cancel' }}</UiButton>
      <UiButton
        v-if="assignedRoomId === null"
        variant="primary"
        :disabled="creating || !name.trim() || !selectedRegionId"
        @click="submit"
      >
        {{ creating ? 'Creating…' : 'Create room' }}
      </UiButton>
    </div>
  </UiDialog>
</template>
