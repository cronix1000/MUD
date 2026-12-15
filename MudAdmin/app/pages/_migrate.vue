<script setup lang="ts">
interface Applied { version: number; name: string; applied_at: number; note: string | null }
interface Pending { version: number; name: string; sql: string[] }
interface Backup { path: string; mtime: number; size: number }

definePageMeta({ layout: 'admin' })

const { data, refresh } = await useFetch<{ applied: Applied[]; pending: Pending[]; backups: Backup[] }>(
  '/api/migrate/status',
)

const running = ref(false)
const lastResult = ref<null | { backup: string | null; results: Array<{ version: number; name: string; ok: boolean; error?: string }> }>(null)
const error = ref<string | null>(null)

async function runPending() {
  running.value = true
  error.value = null
  try {
    lastResult.value = await $fetch('/api/migrate/run', { method: 'POST', body: { backup: true } })
    await refresh()
  } catch (e: unknown) {
    const err = e as { data?: { statusMessage?: string }; statusMessage?: string }
    error.value = err?.data?.statusMessage ?? err?.statusMessage ?? 'Run failed'
  } finally {
    running.value = false
  }
}

async function synthesize() {
  running.value = true
  error.value = null
  try {
    const result = await $fetch<{ synthesized: Applied[]; skipped: number[] }>(
      '/api/migrate/synthesize',
      { method: 'POST' },
    )
    lastResult.value = {
      backup: null,
      results: result.synthesized.map((m) => ({
        version: m.version,
        name: m.name,
        ok: true,
      })),
    }
    await refresh()
  } catch (e: unknown) {
    const err = e as { data?: { statusMessage?: string }; statusMessage?: string }
    error.value = err?.data?.statusMessage ?? err?.statusMessage ?? 'Synthesize failed'
  } finally {
    running.value = false
  }
}

function fmtBytes(n: number) {
  if (n < 1024) return `${n} B`
  if (n < 1024 * 1024) return `${(n / 1024).toFixed(1)} KB`
  return `${(n / 1024 / 1024).toFixed(2)} MB`
}

function fmtTs(ms: number) {
  return new Date(Number(ms)).toLocaleString()
}
</script>

<template>
  <div class="max-w-4xl space-y-6">
    <div>
      <h2 class="text-2xl font-bold font-mono">Migrations</h2>
      <p class="mt-1">
        Manual database migrations. A <code>pg_dump</code> backup of <code>MUD_DATABASE_URL</code> is created automatically before any pending migration runs.
        Click <strong>Run pending</strong> to apply.
      </p>
    </div>

    <div v-if="error" class="notice notice-error">
      {{ error }}
    </div>

    <div v-if="lastResult" class="p-4 panel">
      <h3 class="font-bold mb-2">Last run</h3>
      <div v-if="lastResult.backup" class="mb-2">
        Backup: <code>{{ lastResult.backup }}</code>
      </div>
      <ul class="space-y-1">
        <li v-for="r in lastResult.results" :key="r.version" class="font-mono">
          <span :class="r.ok ? 'text-navy' : 'text-error'">
            [{{ r.ok ? 'OK' : 'ERR' }}]
          </span>
          #{{ r.version }} {{ r.name }}
          <span v-if="r.error" class="text-error"> — {{ r.error }}</span>
        </li>
      </ul>
    </div>

    <section>
      <h3 class="text-dim mb-2">Pending ({{ data?.pending.length ?? 0 }})</h3>
      <div v-if="!data?.pending.length" class="text-dim">No pending migrations.</div>
      <ul v-else class="space-y-2">
        <li
          v-for="p in data?.pending"
          :key="p.version"
          class="p-3 panel"
        >
          <div class="flex items-center justify-between mb-2">
            <div class="font-mono">
              <span class="text-dim">#{{ p.version }}</span> {{ p.name }}
            </div>
          </div>
          <pre class="p-2 overflow-x-auto">{{ p.sql.join('\n') }}</pre>
        </li>
      </ul>
      <button
        v-if="data?.pending.length"
        class="mt-3 btn-primary"
        :disabled="running"
        @click="runPending"
      >
        {{ running ? 'Running…' : `Run ${data?.pending.length} pending (with backup)` }}
      </button>
      <details class="mt-4">
        <summary class="cursor-pointer">Schema is already up to date but applied list looks wrong?</summary>
        <p class="mt-2">
          If the database schema was created by a different tool (C++ server loaders,
          hand-applied SQL, legacy cutover) and <code>_meta._migrations</code> is empty,
          click below to scan the live schema and backfill the applied log without
          re-running any DDL. Safe to run any time; only marks a migration as applied
          when its key effect (a table or column) already exists.
        </p>
        <button
          class="mt-2"
          @click="synthesize"
        >
          Synthesize applied log from current schema
        </button>
      </details>
    </section>

    <section>
      <h3 class="text-dim mb-2">Applied ({{ data?.applied.length ?? 0 }})</h3>
      <table class="w-full">
        <thead class="text-left text-dim">
          <tr>
            <th class="px-2 py-1">Version</th>
            <th class="px-2 py-1">Name</th>
            <th class="px-2 py-1">Applied</th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="a in data?.applied" :key="a.version" class="font-mono border-t border-shadow">
            <td class="px-2 py-1">{{ a.version }}</td>
            <td class="px-2 py-1">{{ a.name }}</td>
            <td class="px-2 py-1">{{ fmtTs(a.applied_at) }}</td>
          </tr>
          <tr v-if="!data?.applied.length">
            <td colspan="3" class="px-2 py-3 text-center text-dim">None applied yet.</td>
          </tr>
        </tbody>
      </table>
    </section>

    <section>
      <h3 class="text-dim mb-2">Backups ({{ data?.backups.length ?? 0 }})</h3>
      <div v-if="!data?.backups.length" class="text-dim">No backups on disk.</div>
      <table v-else class="w-full">
        <thead class="text-left text-dim">
          <tr>
            <th class="px-2 py-1">File</th>
            <th class="px-2 py-1">Modified</th>
            <th class="px-2 py-1">Size</th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="b in data?.backups" :key="b.path" class="font-mono border-t border-shadow">
            <td class="px-2 py-1 truncate max-w-md" :title="b.path">{{ b.path }}</td>
            <td class="px-2 py-1">{{ fmtTs(b.mtime) }}</td>
            <td class="px-2 py-1">{{ fmtBytes(b.size) }}</td>
          </tr>
        </tbody>
      </table>
    </section>
  </div>
</template>
