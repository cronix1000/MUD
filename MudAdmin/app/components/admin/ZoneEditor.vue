<script setup lang="ts">
import { resolveWikiId } from '~/utils/wikiId'

const props = defineProps<{
  entityId: string
}>()
const emit = defineEmits<{ close: [] }>()

const { data, refresh } = await useFetch<{
  record: { entity_type: string; entity_id: string; doc: Record<string, unknown>; parent_id: string | null; updated_at: string }
}>(() => `/api/entities/zone/${encodeURIComponent(props.entityId)}`)

const currentDoc = ref<Record<string, unknown>>({})
const parentId = ref('')

watchEffect(() => {
  if (!data.value?.record) return
  currentDoc.value = data.value.record.doc
  parentId.value = data.value.record.parent_id ?? ''
})

const regionId = computed(() => String(currentDoc.value.region_id ?? props.entityId.split('::')[0] ?? ''))
const zoneId = computed(() => Number(currentDoc.value.zone_id ?? Number(props.entityId.split('::')[1] ?? 0)))

const name = ref('')
const description = ref('')
const isActive = ref(true)
const scriptRef = ref('')
const rulesText = ref('')
const toast = useToast()
const { dirty, markLoaded, markRaw } = useDraftDirty(() => [name.value, description.value, isActive.value, scriptRef.value, rulesText.value, parentId.value])

watchEffect(() => {
  const d = currentDoc.value
  name.value = String(d.name ?? '')
  description.value = String(d.description ?? '')
  isActive.value = d.is_active === undefined ? true : d.is_active === true
  scriptRef.value = String(d.zone_script_ref ?? '')
  rulesText.value = d.rules === undefined ? '' : JSON.stringify(d.rules, null, 2)
  markLoaded()
})

const saving = ref(false)
const error = ref<string | null>(null)

const showRaw = ref(false)
const rawText = ref('')
const rawError = ref<string | null>(null)

function openRaw() {
  rawText.value = JSON.stringify(currentDoc.value, null, 2)
  rawError.value = null
  showRaw.value = true
}
function applyRaw() {
  try {
    const parsed = JSON.parse(rawText.value)
    if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) {
      throw new Error('doc must be a JSON object')
    }
    markRaw()
    currentDoc.value = parsed
    rawError.value = null
    showRaw.value = false
  } catch (e) {
    rawError.value = e instanceof Error ? e.message : 'Invalid JSON'
  }
}

async function save() {
  saving.value = true
  error.value = null
  try {
    let rules: unknown = null
    if (rulesText.value.trim()) {
      const parsed = JSON.parse(rulesText.value)
      if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) {
        throw new Error('rules must be an object')
      }
      rules = parsed
    }
    const next: Record<string, unknown> = {
      ...currentDoc.value,
      region_id: regionId.value,
      zone_id: zoneId.value,
      name: name.value.trim(),
      description: description.value,
      is_active: isActive.value === true,
    }
    const script = resolveWikiId(scriptRef.value)
    if (script) next.zone_script_ref = script
    else delete next.zone_script_ref
    if (rules === null) delete next.rules
    else next.rules = rules

    await $fetch(`/api/entities/zone/${encodeURIComponent(props.entityId)}`, {
      method: 'PUT',
      body: { doc: next, parent_id: parentId.value.trim() || null },
    })
    toast.success('Saved')
    await refresh()
  } catch (e: unknown) {
    const err = e as { data?: { statusMessage?: string }; message?: string }
    error.value = err.data?.statusMessage ?? err.message ?? 'Save failed'
  } finally {
    saving.value = false
  }
}
</script>

<template>
  <div class="space-y-4">
    <UiEditorBar
      :title="name || props.entityId"
      :subtitle="props.entityId"
      :dirty="dirty"
      :saving="saving"
      @back="emit('close')"
      @save="save"
    >
      <template #actions>
        <button type="button" @click="openRaw">Raw JSON</button>
      </template>
    </UiEditorBar>

    <div v-if="error" class="notice notice-error">{{ error }}</div>

    <div v-if="showRaw" class="p-4 space-y-2 panel">
      <div class="flex items-center justify-between">
        <h3 class="font-bold">Raw document</h3>
        <div class="flex gap-2">
          <button class="" @click="applyRaw">Apply</button>
          <button class="" @click="showRaw = false">Cancel</button>
        </div>
      </div>
      <textarea v-model="rawText" rows="16" class="w-full font-mono"></textarea>
      <p v-if="rawError" class="text-error">{{ rawError }}</p>
    </div>

    <div class="p-4 panel">
      <h3 class="font-bold mb-2">Identity</h3>
      <div class="grid grid-cols-4 gap-3">
        <label class="">
          <span class="block mb-1">region_id</span>
          <input :value="regionId" disabled class="w-full font-mono" />
        </label>
        <label class="">
          <span class="block mb-1">zone_id</span>
          <input :value="zoneId" disabled type="number" class="w-full" />
        </label>
        <label class="col-span-2">
          <span class="block mb-1">name</span>
          <input v-model="name" class="w-full" />
        </label>
        <label class="col-span-3">
          <AdminWikiText v-model="description" :rows="3" />
        </label>
        <label class="flex items-end gap-2 pb-1">
          <input v-model="isActive" type="checkbox" />
          <span>is_active</span>
        </label>
      </div>
      <p class="mt-2 text-dim">The zone key is fixed at creation ({{ regionId }}::{{ zoneId }}). Create a new zone to change it.</p>
    </div>

    <div class="p-4 panel">
      <h3 class="font-bold mb-2">Script</h3>
      <label class="block">
        <span class="block mb-1">zone_script_ref</span>
        <AdminWikiIdInput v-model="scriptRef" placeholder="zone script id" />
      </label>
    </div>

    <div class="p-4 panel">
      <h3 class="font-bold mb-2">Advanced</h3>
      <div class="space-y-3">
        <label class="block">
          <span class="block mb-1">parent_id (prototype inheritance)</span>
          <input v-model="parentId" placeholder="zone id to inherit from, e.g. floor1::2" class="w-full font-mono" />
        </label>
        <label class="block">
          <span class="block mb-1">rules (JSON object — empty removes)</span>
          <textarea v-model="rulesText" rows="5" class="w-full font-mono" />
        </label>
      </div>
    </div>
  </div>
</template>
