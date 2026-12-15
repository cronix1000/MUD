<script setup lang="ts">
import { ENTITY_SCHEMAS } from '~/utils/entitySchemas'

const props = defineProps<{
  entityType: string
}>()

const emit = defineEmits<{ created: [id: string]; close: [] }>()

const toast = useToast()

const schema = computed(() => ENTITY_SCHEMAS[props.entityType]!)

const id = ref('')
const name = ref('')
const description = ref('')
const parentId = ref('')
const creating = ref(false)
const error = ref<string | null>(null)

const isRoom = computed(() => props.entityType === 'room')
const isZone = computed(() => props.entityType === 'zone')
const isDialogue = computed(() => props.entityType === 'dialogue')
const isMob = computed(() => props.entityType === 'mob')

const dialogueMode = ref<'node' | 'voice'>('node')
const dialogueText = ref('')
const roomRegion = ref('')
const roomTerrain = ref('')
const roomWidth = ref(10)
const roomHeight = ref(8)
const suggestedRoomId = ref<number | null>(null)
const mobChar = ref('M')
const mobHp = ref(100)
const mobLevel = ref(1)
const mobAi = ref('none')

interface ListResponse { rows: Array<{ entity_id: string; doc: Record<string, unknown>; parent_id: string | null }> }

const { data: sameType } = useFetch<ListResponse>(() => `/api/entities/${props.entityType}`, {
  query: { limit: 500 },
  watch: [() => props.entityType],
})

const needsRegions = computed(() => isRoom.value || isZone.value)
const { data: regionsData } = useFetch<ListResponse>('/api/entities/region', {
  query: { limit: 500 },
  immediate: false,
  watch: [needsRegions],
})

const needsTerrains = computed(() => isRoom.value)
const { data: terrainsData } = useFetch<ListResponse>('/api/entities/terrain', {
  query: { limit: 500 },
  immediate: false,
  watch: [needsTerrains],
})

const suggestedZoneId = computed(() => {
  if (!isZone.value || !roomRegion.value) return null
  const used = (sameType.value?.rows ?? [])
    .filter((z) => String(z.doc.region_id ?? '') === roomRegion.value)
    .map((z) => Number(z.doc.zone_id ?? 0))
  return used.length ? Math.max(...used) + 1 : 1
})

const terrainSymbols = computed(() =>
  (terrainsData.value?.rows ?? []).map((r) => String(r.doc.symbol ?? r.entity_id)).filter(Boolean),
)

watch(roomRegion, async (region) => {
  suggestedRoomId.value = null
  if (!region) return
  try {
    const res = await $fetch<{ suggested_room_id: number }>('/api/rooms/next-free-id', {
      query: { region_id: region },
    })
    suggestedRoomId.value = Number(res.suggested_room_id)
  } catch {
    suggestedRoomId.value = null
  }
})

function blankLayout(w: number, h: number): string[] {
  const cols = Math.min(Math.max(Math.trunc(w) || 10, 1), 200)
  const rows = Math.min(Math.max(Math.trunc(h) || 8, 1), 200)
  return Array.from({ length: rows }, () => '.'.repeat(cols))
}

function buildId(): string | null {
  if (isRoom.value) {
    if (!roomRegion.value || !suggestedRoomId.value) return null
    return `${roomRegion.value}::${suggestedRoomId.value}`
  }
  if (isZone.value) {
    if (!roomRegion.value || !suggestedZoneId.value) return null
    return `${roomRegion.value}::${suggestedZoneId.value}`
  }
  return id.value.trim() || null
}

function buildDoc(): Record<string, unknown> | null {
  const nm = name.value.trim()
  if (isRoom.value) {
    if (!nm) return null
    return {
      region_id: roomRegion.value,
      room_id: suggestedRoomId.value,
      name: nm,
      description: description.value.trim(),
      terrain: roomTerrain.value.trim() || null,
      width: Math.min(Math.max(Math.trunc(roomWidth.value) || 10, 1), 200),
      height: Math.min(Math.max(Math.trunc(roomHeight.value) || 8, 1), 200),
      layout: blankLayout(roomWidth.value, roomHeight.value),
      spawn_x: 0,
      spawn_y: 0,
      zone_id: 0,
      scripts: {},
      exits: {},
      spawns: [],
    }
  }
  if (isZone.value) {
    if (!nm) return null
    return {
      region_id: roomRegion.value,
      zone_id: suggestedZoneId.value,
      name: nm,
      description: '',
      is_active: true,
      rules: {},
    }
  }
  if (isDialogue.value) {
    if (dialogueMode.value === 'node') return { text: dialogueText.value.trim(), options: [] }
    return { idle: [], combat: [], death: [] }
  }
  if (isMob.value) {
    if (!nm) return null
    if (parentId.value) return { name: nm }
    return {
      name: nm,
      char: mobChar.value || 'M',
      hp: Number(mobHp.value) || 100,
      level: Number(mobLevel.value) || 1,
      ai: mobAi.value || 'none',
      attack_damage: 0,
      attack_speed: 0,
      critical_chance: 0,
      critical_multiplier: 1.5,
      stat: { strength: 0, dexterity: 0, intelligence: 0 },
    }
  }
  return nm ? { name: nm } : null
}

const ready = computed(() => !!buildId() && !!buildDoc())

async function create() {
  const newId = buildId()
  const doc = buildDoc()
  if (!newId || !doc) {
    error.value = isRoom.value || isZone.value ? 'Region and name are required' : 'Id and name are required'
    return
  }
  creating.value = true
  error.value = null
  try {
    await $fetch(`/api/entities/${props.entityType}`, {
      method: 'POST',
      body: { id: newId, doc, parent_id: (!isRoom.value && !isZone.value && parentId.value.trim()) || null },
    })
    toast.success(`Created ${newId}`)
    emit('created', newId)
    await navigateTo(`/entities/${props.entityType}/${encodeURIComponent(newId)}`)
  } catch (e: unknown) {
    const err = e as { data?: { statusMessage?: string } }
    error.value = err.data?.statusMessage ?? 'Create failed'
    toast.error(error.value)
  } finally {
    creating.value = false
  }
}

const showParent = computed(() => !isRoom.value && !isZone.value && !isDialogue.value)

const dialogTitle = computed(() => `New ${schema.value.singular}`)
</script>

<template>
  <UiDialog :title="dialogTitle" width="760px" icon="document" @close="$emit('close')">
    <div class="dialog-body flex-col max-h-[60vh] overflow-y-auto">
      <template v-if="isDialogue">
        <div class="flex gap-2">
          <button
            type="button"
            :class="dialogueMode === 'node' ? 'is-toggled' : ''"
            @click="dialogueMode = 'node'"
          >Dialogue node</button>
          <button
            type="button"
            :class="dialogueMode === 'voice' ? 'is-toggled' : ''"
            @click="dialogueMode = 'voice'"
          >Voice set</button>
        </div>
        <p class="text-dim">
          <template v-if="dialogueMode === 'node'">A node is one NPC speech with player options linking to other nodes (or EXIT).</template>
          <template v-else>A voice set is a bag of random idle/combat/death barks for mobs.</template>
        </p>
      </template>

      <div class="grid grid-cols-[160px_1fr] gap-2 items-center">
        <template v-if="isRoom || isZone">
          <label class="font-mono" for="create-region">Region <span class="text-error">*</span></label>
          <select id="create-region" v-model="roomRegion" class="w-full font-mono">
            <option value="">— pick a region —</option>
            <option v-for="r in regionsData?.rows ?? []" :key="r.entity_id" :value="r.entity_id">{{ r.entity_id }}{{ typeof r.doc.name === 'string' && r.doc.name ? ' — ' + r.doc.name : '' }}</option>
          </select>
        </template>

        <template v-if="isRoom">
          <label class="font-mono" for="create-room-id">Room Id (auto)</label>
          <input id="create-room-id" :value="roomRegion ? suggestedRoomId ?? '…' : ''" disabled class="w-full font-mono" />
        </template>

        <template v-if="isZone">
          <label class="font-mono" for="create-zone-id">Zone Id (auto)</label>
          <input id="create-zone-id" :value="roomRegion ? suggestedZoneId ?? '…' : ''" disabled class="w-full font-mono" />
        </template>

        <template v-if="!isRoom && !isZone">
          <label class="font-mono" for="create-id">{{ schema.idLabel }} <span class="text-error">*</span></label>
          <input id="create-id" v-model="id" :placeholder="schema.idPlaceholder ?? ''" class="w-full font-mono" @keydown.enter="create" />
        </template>

        <template v-if="!isDialogue">
          <label class="font-mono" for="create-name">Name <span class="text-error">*</span></label>
          <input id="create-name" v-model="name" placeholder="Entry Hall" class="w-full" @keydown.enter="create" />
        </template>

        <template v-if="isDialogue && dialogueMode === 'node'">
          <label class="font-mono" for="create-dialogue-text">Opening text</label>
          <input id="create-dialogue-text" v-model="dialogueText" placeholder="Welcome to my forge, traveler." class="w-full" @keydown.enter="create" />
        </template>

        <template v-if="isRoom">
          <label class="font-mono" for="create-terrain">Terrain</label>
          <input id="create-terrain" v-model="roomTerrain" list="create-panel-terrains" placeholder="grass" class="w-full font-mono" />
          <datalist id="create-panel-terrains">
            <option v-for="t in terrainSymbols" :key="t" :value="t"></option>
          </datalist>

          <label class="font-mono" for="create-width">Width</label>
          <input id="create-width" v-model.number="roomWidth" type="number" min="1" max="200" class="w-full" />

          <label class="font-mono" for="create-height">Height</label>
          <input id="create-height" v-model.number="roomHeight" type="number" min="1" max="200" class="w-full" />

          <label class="font-mono" for="create-description">Description</label>
          <input id="create-description" v-model="description" placeholder="A dusty entrance." class="w-full" @keydown.enter="create" />
        </template>

        <template v-if="isMob && !parentId">
          <label class="font-mono" for="create-mob-char">Char</label>
          <input id="create-mob-char" v-model="mobChar" class="w-full font-mono" />

          <label class="font-mono" for="create-mob-hp">HP</label>
          <input id="create-mob-hp" v-model.number="mobHp" type="number" min="1" class="w-full" />

          <label class="font-mono" for="create-mob-level">Level</label>
          <input id="create-mob-level" v-model.number="mobLevel" type="number" min="1" class="w-full" />

          <label class="font-mono" for="create-mob-ai">AI</label>
          <input id="create-mob-ai" v-model="mobAi" class="w-full font-mono" />
        </template>

        <template v-if="showParent">
          <label class="font-mono" for="create-parent">Parent <span class="text-dim">(optional — inherit from another {{ schema.singular.toLowerCase() }})</span></label>
          <select id="create-parent" v-model="parentId" class="w-full font-mono">
            <option value="">— none —</option>
            <option v-for="r in sameType?.rows ?? []" :key="r.entity_id" :value="r.entity_id">{{ r.entity_id }}{{ typeof r.doc.name === 'string' && r.doc.name ? ' — ' + r.doc.name : '' }}</option>
          </select>
        </template>
      </div>

      <p v-if="isRoom" class="text-dim">Room Id is the next free id for the region. The layout starts as a blank grid — paint it in the editor.</p>

      <p v-if="error" class="notice notice-error">{{ error }}</p>
    </div>

    <div class="dialog-actions">
      <UiButton @click="$emit('close')">Cancel</UiButton>
      <UiButton variant="primary" :loading="creating" :disabled="!ready" @click="create">
        {{ creating ? 'Creating…' : `Create ${schema.singular}` }}
      </UiButton>
    </div>
  </UiDialog>
</template>
