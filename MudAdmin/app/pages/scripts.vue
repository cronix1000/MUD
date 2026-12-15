<script setup lang="ts">
definePageMeta({ layout: 'admin' })

interface ScriptListResponse {
  type: string
  root: string
  scripts: Array<{ path: string; size: number; mtime: number }>
}

const type = ref<'room' | 'mob' | 'quest' | 'interactable' | 'system' | 'skills'>('room')

const { data, refresh } = await useFetch<ScriptListResponse>('/api/scripts/list', {
  query: { type },
})

watch(type, () => refresh())

const fileBody = ref<string | null>(null)
const previewing = ref<string | null>(null)
const previewError = ref<string | null>(null)
const validateResults = ref<Array<{ path: string; ok: boolean; error?: string; missing?: boolean }> | null>(null)

useStatusText(() => `${data.value?.scripts.length ?? 0} ${type.value} scripts`)

function vscodeUrl(path: string): string {
  if (!data.value?.root) return '#'
  const abs = `${data.value.root.replace(/\\/g, '/')}/${path}`
  return `vscode://file/${encodeURI(abs).replace(/^\//, '')}`
}

async function preview(path: string) {
  previewing.value = path
  previewError.value = null
  fileBody.value = null
  try {
    const res = await $fetch<{ body: string }>(`/api/scripts/${path}`)
    fileBody.value = res.body
  } catch (e: unknown) {
    const err = e as { data?: { statusMessage?: string } }
    previewError.value = err.data?.statusMessage ?? 'Failed to load'
  }
}

async function validateAll() {
  const paths = (data.value?.scripts ?? []).map((s) => s.path)
  if (!paths.length) return
  const res = await $fetch<{ results: typeof validateResults.value }>('/api/scripts/validate', {
    method: 'POST',
    body: { paths },
  })
  validateResults.value = res.results
}

function fmtTs(ms: number) {
  return new Date(ms).toLocaleString()
}

function fmtBytes(n: number) {
  if (n < 1024) return `${n} B`
  if (n < 1024 * 1024) return `${(n / 1024).toFixed(1)} KB`
  return `${(n / 1024 / 1024).toFixed(2)} MB`
}
</script>

<template>
  <div class="space-y-2">
    <div class="toolbar">
      <span class="font-bold font-mono">Scripts</span>
      <span class="divider" />
      <span class="text-dim">Click a script to preview it. Editing happens in VSCode — this page is read-only.</span>
      <span class="flex-1" />
      <select v-model="type" aria-label="Script type" class="font-mono">
        <option value="room">room</option>
        <option value="mob">mob</option>
        <option value="quest">quest</option>
        <option value="interactable">interactable</option>
        <option value="system">system</option>
        <option value="skills">skills</option>
      </select>
      <UiButton variant="primary" size="sm" @click="validateAll">Validate all</UiButton>
    </div>

    <div class="flex items-start gap-2">
      <div class="listview-box w-[28rem] shrink-0 max-h-[70vh]">
        <table class="listview">
          <thead>
            <tr>
              <th>Path</th>
              <th class="w-44">Modified</th>
              <th class="w-16">Size</th>
              <th class="w-16"></th>
            </tr>
          </thead>
          <tbody>
            <tr v-if="!(data?.scripts ?? []).length">
              <td colspan="4" class="text-center text-dim py-3">No .lua files in scripts/{{ type }}/</td>
            </tr>
            <tr
              v-for="s in data?.scripts ?? []"
              :key="s.path"
              class="cursor-pointer"
              :class="previewing === s.path ? 'is-selected' : ''"
              @click="preview(s.path)"
            >
              <td class="font-mono">{{ s.path }}</td>
              <td class="whitespace-nowrap text-dim">{{ fmtTs(s.mtime) }}</td>
              <td class="whitespace-nowrap">{{ fmtBytes(s.size) }}</td>
              <td class="text-right whitespace-nowrap">
                <a :href="vscodeUrl(s.path)" target="_blank" @click.stop>VSCode</a>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
      <div class="flex-1 min-w-0">
        <div v-if="!previewing" class="text-dim">Click a script on the left to preview it here.</div>
        <template v-else>
          <div class="mb-1 font-mono">{{ previewing }}</div>
          <pre v-if="fileBody" class="term p-2 overflow-auto font-mono h-[70vh]">{{ fileBody }}</pre>
          <div v-if="previewError" class="text-error">{{ previewError }}</div>
        </template>
      </div>
    </div>

    <div v-if="validateResults" class="p-3 panel">
      <h3 class="font-bold mb-2">Validation results</h3>
      <ul class="font-mono space-y-1">
        <li v-for="v in validateResults" :key="v.path">
          <span :class="v.ok ? 'text-navy' : 'text-error'">[{{ v.ok ? 'OK' : 'ERR' }}]</span>
          {{ v.path }}
          <span v-if="v.error" class="text-dim">— {{ v.error }}</span>
        </li>
      </ul>
    </div>
  </div>
</template>
