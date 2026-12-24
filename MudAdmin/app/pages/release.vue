<script setup lang="ts">
import type { ConfirmOptions } from '~/components/ui/UiConfirmDialog.vue'

definePageMeta({ layout: 'admin' })

interface ReleaseRecord {
  version: number
  note: string | null
  released_by: string | null
  released_at: string
}

interface ReleaseStatus {
  configured: boolean
  prod: {
    reachable: boolean
    error: string | null
    latest: ReleaseRecord | null
    pendingMigrations: Array<{ version: number; name: string }>
    history: ReleaseRecord[]
  } | null
  beta: { latest: ReleaseRecord | null; entityCount: number }
  diff: { added: number; changed: number; removed: number }
}

interface ReleaseRunResult {
  version: number
  note: string | null
  releasedBy: string | null
  releasedAt: string
  entityCount: number
  backup: string
  migrations: Array<{ version: number; name: string; ok: boolean; error?: string }>
}

const toast = useToast()
const confirmRef = ref<{ ask: (opts: ConfirmOptions) => Promise<boolean> } | null>(null)

const { data, refresh } = await useFetch<ReleaseStatus>('/api/release/status')

useStatusText(() => {
  if (!data.value?.configured) return 'Releases not configured'
  if (!data.value.prod?.reachable) return 'Production unreachable'
  const version = data.value.prod.latest?.version
  return version ? `Game v${version}` : 'Not released yet'
})

const releasing = ref(false)
const syncing = ref(false)
const showReleaseDialog = ref(false)
const releaseNote = ref('')

const unreleasedChanges = computed(() => {
  const d = data.value?.diff
  if (!d) return 0
  return d.added + d.changed + d.removed
})

const canRelease = computed(() => Boolean(data.value?.configured && data.value.prod?.reachable))

function fileName(p: string): string {
  return p.split(/[\\/]/).pop() ?? p
}

function fmtDate(iso: string): string {
  return new Date(iso).toLocaleString()
}

function askRelease() {
  releaseNote.value = ''
  showReleaseDialog.value = true
}

async function doRelease() {
  releasing.value = true
  try {
    const res = await $fetch<ReleaseRunResult>('/api/release/run', {
      method: 'POST',
      body: { note: releaseNote.value.trim() || null },
    })
    const migrations = res.migrations.length ? ` (${res.migrations.length} migration${res.migrations.length === 1 ? '' : 's'} applied)` : ''
    toast.success(`Released v${res.version}${migrations}. Backup: ${fileName(res.backup)}. Restart the production server to go live.`)
    showReleaseDialog.value = false
    await refresh()
  } catch (e: unknown) {
    const err = e as { data?: { statusMessage?: string } }
    toast.error(err.data?.statusMessage ?? 'Release failed')
  } finally {
    releasing.value = false
  }
}

async function doSync() {
  const ok = await confirmRef.value?.ask({
    title: 'Sync beta from production?',
    body: "Replace the beta world with production's current content. Unreleased beta changes are discarded. A pre-sync backup of beta is created first.",
    confirmLabel: 'Sync',
    danger: true,
  })
  if (!ok) return
  syncing.value = true
  try {
    const res = await $fetch<{ entityCount: number; backup: string }>('/api/release/sync', { method: 'POST' })
    toast.success(`Beta synced with production (${res.entityCount} entities). Backup: ${fileName(res.backup)}`)
    await refresh()
  } catch (e: unknown) {
    const err = e as { data?: { statusMessage?: string } }
    toast.error(err.data?.statusMessage ?? 'Sync failed')
  } finally {
    syncing.value = false
  }
}
</script>

<template>
  <div class="space-y-2">
    <div class="toolbar">
      <span class="font-bold font-mono">Release</span>
      <span class="divider" />
      <span class="text-dim">Promote the beta world to production and bump the game version. Player data is never touched.</span>
      <span class="flex-1" />
      <UiButton :disabled="!canRelease" :loading="syncing" @click="doSync">Sync beta from prod</UiButton>
      <UiButton variant="primary" :disabled="!canRelease" @click="askRelease">Release to prod</UiButton>
    </div>

    <div v-if="!data?.configured" class="notice notice-error">
      Releases are not configured on this admin. Set MUD_DATABASE_URL_PROD to the production database URL.
    </div>
    <div v-else-if="!data.prod?.reachable" class="notice notice-error">
      Production database unreachable: {{ data.prod?.error }}
    </div>

    <template v-if="data?.configured && data.prod?.reachable">
      <div class="panel">
        <div class="grid grid-cols-[160px_1fr] gap-x-3 gap-y-1 items-center">
          <span class="text-dim">Released version</span>
          <span v-if="data.prod.latest">
            <span class="font-bold font-mono">v{{ data.prod.latest.version }}</span>
            <span v-if="data.prod.latest.note"> — {{ data.prod.latest.note }}</span>
          </span>
          <span v-else class="text-dim">Nothing released yet</span>
          <span class="text-dim">Released at</span>
          <span>{{ data.prod.latest ? fmtDate(data.prod.latest.released_at) : '—' }}</span>
          <span class="text-dim">Released by</span>
          <span>{{ data.prod.latest?.released_by ?? '—' }}</span>
          <span class="text-dim">Beta entities</span>
          <span>{{ data.beta.entityCount }}</span>
        </div>
      </div>

      <div v-if="unreleasedChanges > 0" class="notice notice-warn">
        Beta has unreleased changes: {{ data.diff.added }} new, {{ data.diff.changed }} changed, {{ data.diff.removed }} removed.
      </div>
      <div v-else class="notice notice-ok">Beta is in sync with production.</div>

      <div v-if="data.prod.pendingMigrations.length" class="notice notice-warn">
        Production is missing {{ data.prod.pendingMigrations.length }}
        migration{{ data.prod.pendingMigrations.length === 1 ? '' : 's' }}; the release will apply
        {{ data.prod.pendingMigrations.map((m) => `v${m.version}`).join(', ') }} first.
      </div>

      <div class="listview-box">
        <table class="listview">
          <thead>
            <tr>
              <th>Version</th>
              <th>Note</th>
              <th>Released by</th>
              <th class="w-48">When</th>
            </tr>
          </thead>
          <tbody>
            <tr v-if="!(data.prod.history ?? []).length">
              <td colspan="4" class="text-center text-dim py-3">No releases yet. Release to create v1.</td>
            </tr>
            <tr v-for="r in data.prod.history" :key="r.version">
              <td class="font-mono">v{{ r.version }}</td>
              <td>{{ r.note ?? '' }}</td>
              <td>{{ r.released_by ?? '' }}</td>
              <td class="whitespace-nowrap">{{ fmtDate(r.released_at) }}</td>
            </tr>
          </tbody>
        </table>
      </div>
    </template>

    <UiDialog v-if="showReleaseDialog" title="Release to production" icon="box" width="480px" :closable="!releasing" @close="showReleaseDialog = false">
      <form class="dialog-body flex-col gap-2" @submit.prevent="doRelease">
        <div class="flex gap-3 items-start">
          <UiIcon name="warning" :size="32" class="shrink-0" />
          <p>
            Copy all {{ data?.beta.entityCount ?? 0 }} beta world entities to production and record the next game version.
            A pre-release backup of production is created first; player data is never touched.
            The production server keeps running the old world until you restart it from the production admin's Server console.
          </p>
        </div>
        <label for="release-note">Note (optional)</label>
        <textarea id="release-note" v-model="releaseNote" rows="2" maxlength="500" :disabled="releasing" />
        <div class="dialog-actions">
          <UiButton size="sm" class="mr-auto" :disabled="releasing" @click="showReleaseDialog = false">Cancel</UiButton>
          <UiButton size="sm" variant="primary" type="submit" :loading="releasing">Release</UiButton>
        </div>
      </form>
    </UiDialog>

    <UiConfirmDialog ref="confirmRef" />
  </div>
</template>
