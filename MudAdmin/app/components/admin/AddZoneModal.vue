<script setup lang="ts">
const props = defineProps<{
  regionId: string
  regionName?: string
  existingZoneIds: number[]
}>()

const emit = defineEmits<{
  (e: 'created', zone: { region_id: string; zone_id: number; name: string }): void
  (e: 'close'): void
}>()

const toast = useToast()

const open = ref(true)

const name = ref('')
const description = ref('')
const rulesJson = ref<string>('{"pvp":"safe","magic":"open","recall":"allow","summon":"block","respawn":{"rate":1800,"capacity":5},"instance_scope":"shared"}')
const zoneScriptRef = ref('')
const zoneIdInput = ref<number | null>(null)
const creating = ref(false)
const error = ref<string | null>(null)

const dialogTitle = computed(() =>
  `Add zone to ${props.regionId}${props.regionName ? ' — ' + props.regionName : ''}`,
)

watch(() => props.regionId, () => { suggestNextId() }, { immediate: true })

function suggestNextId() {
  if (props.existingZoneIds.length === 0) {
    zoneIdInput.value = 1
    return
  }
  const used = new Set(props.existingZoneIds)
  let n = 1
  while (used.has(n)) n++
  zoneIdInput.value = n
}

function close() {
  open.value = false
  emit('close')
}

async function submit() {
  if (!name.value.trim()) {
    error.value = 'Name is required'
    return
  }
  if (zoneIdInput.value === null || Number.isNaN(zoneIdInput.value) || zoneIdInput.value <= 0) {
    error.value = 'Zone Id is required and must be a positive integer'
    return
  }
  if (props.existingZoneIds.includes(zoneIdInput.value)) {
    error.value = `Zone #${zoneIdInput.value} already exists in ${props.regionId}. Pick a different id.`
    return
  }
  let parsedRules: unknown = null
  try {
    parsedRules = JSON.parse(rulesJson.value)
  } catch {
    error.value = 'Rules JSON is not valid JSON'
    return
  }
  creating.value = true
  error.value = null
  try {
    await $fetch('/api/entities/zone', {
      method: 'POST',
      body: {
        id: `${props.regionId}::${zoneIdInput.value}`,
        doc: {
          region_id: props.regionId,
          zone_id: Number(zoneIdInput.value),
          name: name.value.trim(),
          description: description.value || '',
          rules: parsedRules && typeof parsedRules === 'object' ? parsedRules : {},
          zone_script_ref: zoneScriptRef.value.trim() || null,
          is_active: true,
        },
      },
    })
    emit('created', { region_id: props.regionId, zone_id: zoneIdInput.value, name: name.value.trim() })
    open.value = false
  } catch (e: unknown) {
    const err = e as {
      statusCode?: number
      statusMessage?: string
      message?: string
      data?: { statusMessage?: string; data?: { hint?: string } }
    }
    error.value = err.data?.statusMessage ?? err.statusMessage ?? err.message ?? 'Create failed'
    toast.error(error.value)
  } finally {
    creating.value = false
  }
}
</script>

<template>
  <UiDialog v-if="open" :title="dialogTitle" width="640px" icon="globe" @close="close">
    <div class="dialog-body flex-col max-h-[60vh] overflow-y-auto">
      <p v-if="error" class="notice notice-error">{{ error }}</p>

      <div class="grid grid-cols-3 gap-3">
        <label class="block col-span-2">
          <span class="block mb-1">Name <span class="text-error">*</span></span>
          <input v-model="name" class="w-full" />
        </label>

        <label class="block">
          <span class="block mb-1">Zone Id <span class="text-error">*</span></span>
          <input
            v-model.number="zoneIdInput"
            type="number"
            min="1"
            class="w-full font-mono"
          />
        </label>
      </div>

      <label class="block">
        <span class="block mb-1">Description</span>
        <textarea v-model="description" rows="2" class="w-full"></textarea>
      </label>

      <label class="block">
        <span class="block mb-1">Zone script ref <span class="text-dim">(optional — sets path = procedural)</span></span>
        <input
          v-model="zoneScriptRef"
          placeholder="e.g. regions/zones/dungeon_1"
          class="w-full font-mono"
        />
        <span class="block text-dim mt-1">
          Path under <span class="font-mono">ModularMudServer/scripts/</span>. When set, rooms are generated on first player entry (per <span class="font-mono">instance_scope</span> in rules) instead of loaded from <span class="font-mono">world_rooms</span>.
        </span>
      </label>

      <div>
        <span class="block mb-1">Rules JSON</span>
        <textarea
          v-model="rulesJson"
          rows="8"
          class="w-full font-mono"
          spellcheck="false"
        ></textarea>
      </div>
    </div>

    <div class="dialog-actions">
      <UiButton @click="close">Cancel</UiButton>
      <UiButton variant="primary" :disabled="creating" @click="submit">
        {{ creating ? 'Creating…' : 'Create zone' }}
      </UiButton>
    </div>
  </UiDialog>
</template>
