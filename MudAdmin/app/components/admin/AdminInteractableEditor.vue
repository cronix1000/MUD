<script setup lang="ts">
import AdminComponentEditor from './AdminComponentEditor.vue'
import { resolveWikiId } from '~/utils/wikiId'
import { ANSI_COLORS } from '~/utils/ansi'

const props = defineProps<{
  entityId: string
}>()
const emit = defineEmits<{ close: [] }>()

const { data, refresh } = await useFetch<{
  record: { entity_type: string; entity_id: string; doc: Record<string, unknown>; parent_id: string | null; updated_at: string }
}>(() => `/api/entities/interactable/${encodeURIComponent(props.entityId)}`)

const currentDoc = ref<Record<string, unknown>>({})
const parentId = ref('')

watchEffect(() => {
  if (!data.value?.record) return
  currentDoc.value = data.value.record.doc
  parentId.value = data.value.record.parent_id ?? ''
})

const STATION_TYPE_VALUES = ['alchemy_circle', 'forge', 'anvil', 'enchanting_altar']

const draft = reactive({
  name: '',
  char: '',
  description: '',
  color: '',
  station_type: '',
  script: '',
})

const componentsText = ref('')
const toast = useToast()
const { dirty, markLoaded, markRaw } = useDraftDirty(() => [draft, componentsText.value, parentId.value])
const advancedMode = ref(false)
const advancedDirty = ref(false)

watchEffect(() => {
  const d = currentDoc.value
  draft.name = String(d.name ?? '')
  draft.char = String(d.char ?? '')
  draft.description = String(d.description ?? '')
  draft.color = String(d.color ?? '')
  draft.station_type = String(d.station_type ?? '')
  draft.script = String(d.script ?? d.script_ref ?? '')
  componentsText.value = d.components === undefined ? '' : JSON.stringify(d.components, null, 2)
  markLoaded()
})

function parseEnvelope(raw: string): Record<string, unknown> {
  let parsed: unknown = {}
  try {
    parsed = raw.trim() === '' ? {} : JSON.parse(raw)
  } catch {
    return {}
  }
  if (parsed && typeof parsed === 'object' && !Array.isArray(parsed)) {
    const obj = parsed as Record<string, unknown>
    if (obj.components && typeof obj.components === 'object' && !Array.isArray(obj.components)) {
      return obj.components as Record<string, unknown>
    }
    return obj
  }
  return {}
}

const parsedComponents = computed<Record<string, unknown>>(() => {
  const env = parseEnvelope(componentsText.value)
  const out: Record<string, unknown> = { ...env }
  if (out.overrides === undefined && out.messages && typeof out.messages === 'object' && !Array.isArray(out.messages)) {
    out.overrides = out.messages
  }
  delete out.messages
  return out
})

function onTypedComponentsChange(next: Record<string, unknown>) {
  const out: Record<string, unknown> = { ...next }
  if (out.overrides !== undefined) {
    out.messages = out.overrides
    delete out.overrides
  }
  componentsText.value = JSON.stringify(out, null, 2)
  advancedDirty.value = false
}

function onAdvancedTextChange(text: string) {
  componentsText.value = text
  advancedDirty.value = true
}

function adoptAdvancedEdits() {
  advancedDirty.value = false
}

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
    let components: Record<string, unknown> | null = null
    if (componentsText.value.trim()) {
      components = parseEnvelope(componentsText.value)
    }

    const next: Record<string, unknown> = {
      ...currentDoc.value,
      name: draft.name,
      char: draft.char,
      description: draft.description,
      color: draft.color,
      station_type: draft.station_type,
    }
    const script = resolveWikiId(draft.script)
    if (script) next.script = script
    else {
      delete next.script
      delete next.script_ref
    }
    if (components === null) delete next.components
    else next.components = components

    await $fetch(`/api/entities/interactable/${encodeURIComponent(props.entityId)}`, {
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
      :title="draft.name || props.entityId"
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
      <textarea v-model="rawText" rows="18" class="w-full font-mono"></textarea>
      <p v-if="rawError" class="text-error">{{ rawError }}</p>
    </div>

    <div class="p-4 panel">
      <h3 class="font-bold mb-2">Identity</h3>
      <div class="grid grid-cols-3 gap-3">
        <label class="col-span-2">
          <span class="block mb-1">name</span>
          <input v-model="draft.name" class="w-full" />
        </label>
        <label class="">
          <span class="block mb-1">char</span>
          <input v-model="draft.char" maxlength="1" class="w-full font-mono text-center" />
        </label>
        <label class="col-span-3">
          <AdminWikiText v-model="draft.description" :rows="3" />
        </label>
        <label class="">
          <span class="block mb-1">color</span>
          <select v-model="draft.color" class="w-full font-mono">
            <option value="">— none —</option>
            <option v-for="c in ANSI_COLORS" :key="c.code" :value="c.code">{{ c.code }} {{ c.label }}</option>
          </select>
        </label>
        <label class="col-span-2">
          <span class="block mb-1">station_type (crafting station tag)</span>
          <input v-model="draft.station_type" list="station-type-suggestions" class="w-full font-mono" />
          <datalist id="station-type-suggestions">
            <option v-for="s in STATION_TYPE_VALUES" :key="s" :value="s" />
          </datalist>
        </label>
      </div>
    </div>

    <div class="p-4 panel">
      <h3 class="font-bold mb-2">Script</h3>
      <label class="block">
        <span class="block mb-1">script (WikiId, e.g. <span class="font-mono">[[interactable:my_script]]</span>)</span>
        <AdminWikiIdInput v-model="draft.script" />
      </label>
    </div>

    <div class="p-4 panel">
      <h3 class="font-bold mb-2">Components</h3>
      <p class="text-dim mb-3">
        Each component is a typed wrapper over a key under <span class="font-mono">components</span>. Add the ones that apply.
      </p>
      <AdminComponentEditor
        archetype="interactable"
        :row="currentDoc"
        :model-value="parsedComponents"
        @update:model-value="onTypedComponentsChange"
      />
    </div>

    <div class="p-4 panel">
      <h3 class="font-bold mb-2">Advanced</h3>
      <label class="block">
        <span class="block mb-1">parent_id (prototype inheritance)</span>
        <input v-model="parentId" placeholder="interactable id to inherit from, e.g. alchemy_circle" class="w-full font-mono" />
      </label>
    </div>

    <details class="p-4 panel" :open="advancedMode" @toggle="(e) => advancedMode = (e.target as HTMLDetailsElement).open">
      <summary class="font-bold cursor-pointer">Advanced — raw components JSON</summary>
      <p class="mt-2 text-dim mb-2">
        Hand-edit the raw envelope. Saved verbatim on Save. The typed cards above re-render only after you click <strong>Mark typed cards in sync</strong>.
      </p>
      <textarea
        :value="componentsText"
        rows="10"
        class="w-full font-mono"
        @input="(e) => onAdvancedTextChange((e.target as HTMLTextAreaElement).value)"
      />
      <div class="mt-2 flex items-center gap-2">
        <button
          type="button"
          class=""
          @click="adoptAdvancedEdits"
        >Mark typed cards in sync</button>
        <span v-if="advancedDirty" class="text-warn">Raw edits pending — typed cards will overwrite on next Save unless you click above.</span>
      </div>
    </details>
  </div>
</template>
