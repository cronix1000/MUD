<script setup lang="ts">
import type { ConfirmOptions } from '~/components/ui/UiConfirmDialog.vue'

definePageMeta({ layout: 'admin' })

interface Snapshot { path: string; mtime: number; size: number }

const toast = useToast()
const confirmRef = ref<{ ask: (opts: ConfirmOptions) => Promise<boolean> } | null>(null)

const { data, refresh } = await useFetch<{ snapshots: Snapshot[] }>('/api/snapshots/list')

useStatusText(() => `${data.value?.snapshots.length ?? 0} snapshots`)

const creating = ref(false)
const restoring = ref<string | null>(null)

function fileName(p: string): string {
  return p.split(/[\\/]/).pop() ?? p
}

async function createSnapshot() {
  creating.value = true
  try {
    const res = await $fetch<{ path: string; created: boolean }>('/api/snapshots/create', { method: 'POST' })
    toast.success(`Snapshot created: ${fileName(res.path)}`)
    await refresh()
  } catch (e: unknown) {
    const err = e as { data?: { statusMessage?: string } }
    toast.error(err.data?.statusMessage ?? 'Create failed')
  } finally {
    creating.value = false
  }
}

async function restore(s: Snapshot) {
  const ok = await confirmRef.value?.ask({
    title: 'Restore snapshot?',
    body: `Restore ${fileName(s.path)}?\n\nThis will overwrite the live database (MUD_DATABASE_URL). A safety backup is created first.`,
    confirmLabel: 'Restore',
    danger: true,
  })
  if (!ok) return
  restoring.value = s.path
  try {
    const res = await $fetch<{ restored: string; safety_backup: string }>('/api/snapshots/restore', {
      method: 'POST',
      body: { path: s.path },
    })
    toast.success(`Restored. Safety backup: ${fileName(res.safety_backup)}`)
    await refresh()
  } catch (e: unknown) {
    const err = e as { data?: { statusMessage?: string } }
    toast.error(err.data?.statusMessage ?? 'Restore failed')
  } finally {
    restoring.value = null
  }
}

async function deleteSnap(s: Snapshot) {
  const ok = await confirmRef.value?.ask({
    title: 'Delete snapshot?',
    body: `Delete ${fileName(s.path)}? This cannot be undone.`,
    confirmLabel: 'Delete',
    danger: true,
  })
  if (!ok) return
  try {
    await $fetch('/api/snapshots/delete', { method: 'POST', body: { path: s.path } })
    toast.success(`Deleted ${fileName(s.path)}`)
    await refresh()
  } catch (e: unknown) {
    const err = e as { data?: { statusMessage?: string } }
    toast.error(err.data?.statusMessage ?? 'Delete failed')
  }
}

function fmtTs(ms: number) { return new Date(ms).toLocaleString() }
function fmtBytes(n: number) {
  if (n < 1024) return `${n} B`
  if (n < 1024 * 1024) return `${(n / 1024).toFixed(1)} KB`
  return `${(n / 1024 / 1024).toFixed(2)} MB`
}
</script>

<template>
  <div class="space-y-2">
    <div class="toolbar">
      <span class="font-bold font-mono">Snapshots</span>
      <span class="divider" />
      <span class="text-dim">Point-in-time pg_dump copies of the live database. Restore replaces the live database and creates a safety backup first.</span>
      <span class="flex-1" />
      <UiButton variant="primary" :loading="creating" @click="createSnapshot">Create snapshot</UiButton>
    </div>

    <div class="listview-box">
      <table class="listview">
        <thead>
          <tr>
            <th>File</th>
            <th class="w-48">Modified</th>
            <th class="w-24">Size</th>
            <th class="w-32"></th>
          </tr>
        </thead>
        <tbody>
          <tr v-if="!(data?.snapshots ?? []).length">
            <td colspan="4" class="text-center text-dim py-3">No snapshots yet. Click "Create snapshot" to make one.</td>
          </tr>
          <tr v-for="s in data?.snapshots ?? []" :key="s.path">
            <td class="font-mono">{{ fileName(s.path) }}</td>
            <td class="whitespace-nowrap">{{ fmtTs(s.mtime) }}</td>
            <td class="whitespace-nowrap">{{ fmtBytes(s.size) }}</td>
            <td class="text-right whitespace-nowrap">
              <button
                type="button"
                class="btn-link mr-4"
                :disabled="restoring === s.path"
                @click="restore(s)"
              >{{ restoring === s.path ? 'Restoring…' : 'Restore' }}</button>
              <button type="button" class="btn-link btn-danger" @click="deleteSnap(s)">Delete</button>
            </td>
          </tr>
        </tbody>
      </table>
    </div>

    <UiConfirmDialog ref="confirmRef" />
  </div>
</template>
