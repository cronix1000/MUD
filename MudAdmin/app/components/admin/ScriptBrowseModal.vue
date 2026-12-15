<script setup lang="ts">
import type { ScriptKind } from '~/utils/entitySchemas'

const props = defineProps<{
  kind: ScriptKind
}>()

const emit = defineEmits<{ pick: [path: string]; close: [] }>()

interface ScriptItem {
  path: string
  size: number
  mtime: number
}

const scripts = ref<ScriptItem[]>([])
const scriptRoot = ref('')
const loading = ref(false)
const fileBody = ref<string | null>(null)
const previewing = ref<string | null>(null)
const previewError = ref<string | null>(null)

watch(() => props.kind, load, { immediate: true })

async function load() {
  loading.value = true
  previewing.value = null
  fileBody.value = null
  try {
    const res = await $fetch<{ type: string; root: string; scripts: ScriptItem[] }>(`/api/scripts/list`, {
      params: { type: props.kind },
    })
    scripts.value = res.scripts
    scriptRoot.value = res.root
  } finally {
    loading.value = false
  }
}

async function preview(path: string) {
  previewing.value = path
  previewError.value = null
  fileBody.value = null
  try {
    const res = await $fetch<{ path: string; body: string }>(`/api/scripts/${path}`)
    fileBody.value = res.body
  } catch (e: unknown) {
    const err = e as { data?: { statusMessage?: string } }
    previewError.value = err.data?.statusMessage ?? 'Failed to load'
  }
}

function vscodeUrl(path: string): string {
  const abs = scriptRoot.value ? `${scriptRoot.value.replace(/\\/g, '/')}/${path}` : path
  return `vscode://file/${encodeURI(abs).replace(/^\//, '')}`
}
</script>

<template>
  <UiDialog :title="`Pick a script — ${kind}/`" width="720px" icon="script" @close="$emit('close')">
    <div class="dialog-body items-start">
      <div class="flex-1 min-w-0">
        <div v-if="loading" class="text-dim">Loading…</div>
        <div v-else-if="!scripts.length" class="text-dim">No .lua files under {{ kind }}/</div>
        <div v-else class="listview-box max-h-[55vh] overflow-auto">
          <table class="listview">
            <thead>
              <tr>
                <th>Path</th>
                <th class="w-32"></th>
              </tr>
            </thead>
            <tbody>
              <tr
                v-for="s in scripts"
                :key="s.path"
                class="cursor-pointer font-mono"
                :class="previewing === s.path ? 'is-selected' : ''"
                @click="preview(s.path)"
              >
                <td class="truncate">{{ s.path }}</td>
                <td class="whitespace-nowrap">
                  <a :href="vscodeUrl(s.path)" target="_blank" class="text-link">VSCode</a>
                  <button type="button" class="btn-link ml-2" @click.stop="$emit('pick', s.path)">Use</button>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>

      <div class="flex-1 min-w-0">
        <div v-if="!previewing" class="text-dim">Click a path to preview.</div>
        <template v-else>
          <div class="mb-1 truncate font-mono" :title="previewing">{{ previewing }}</div>
          <pre v-if="fileBody" class="term p-2 overflow-auto max-h-[55vh]"><code>{{ fileBody }}</code></pre>
          <p v-if="previewError" class="notice notice-error mt-1">{{ previewError }}</p>
        </template>
      </div>
    </div>
  </UiDialog>
</template>
