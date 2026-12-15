<script setup lang="ts">
definePageMeta({ layout: 'admin' })

interface RegionRow {
  id: string
  name: string
  theme: string
  rooms: number
  zones: number
}

const { data: regionsData, refresh } = await useFetch<{ rows: Array<{ entity_id: string; doc: Record<string, unknown> }> }>(
  '/api/entities/region',
  { query: { limit: 500 } },
)

const { data: roomsData } = await useFetch<{ rows: Array<{ entity_id: string; doc: Record<string, unknown> }> }>(
  '/api/entities/room',
  { query: { limit: 500 } },
)

const { data: zonesData } = await useFetch<{ rows: Array<{ entity_id: string; doc: Record<string, unknown> }> }>(
  '/api/entities/zone',
  { query: { limit: 500 } },
)

function countByRegion(rows: Array<{ entity_id: string; doc: Record<string, unknown> }> | undefined): Map<string, number> {
  const counts = new Map<string, number>()
  for (const r of rows ?? []) {
    const rid = String(r.doc.region_id ?? '')
    if (!rid) continue
    counts.set(rid, (counts.get(rid) ?? 0) + 1)
  }
  return counts
}

const roomCounts = computed(() => countByRegion(roomsData.value?.rows))
const zoneCounts = computed(() => countByRegion(zonesData.value?.rows))

const regions = computed<RegionRow[]>(() =>
  (regionsData.value?.rows ?? []).map((r) => ({
    id: r.entity_id,
    name: String(r.doc.name ?? ''),
    theme: String(r.doc.theme ?? ''),
    rooms: roomCounts.value.get(r.entity_id) ?? 0,
    zones: zoneCounts.value.get(r.entity_id) ?? 0,
  })),
)

useStatusText(() => `${regions.value.length} regions`)

const showCreate = ref(false)
const newRegion = ref({ id: '', name: '', description: '' })
const creating = ref(false)
const error = ref<string | null>(null)

async function createRegion() {
  if (!newRegion.value.id.trim() || !newRegion.value.name.trim()) return
  creating.value = true
  error.value = null
  try {
    await $fetch('/api/entities/region', {
      method: 'POST',
      body: {
        id: newRegion.value.id.trim(),
        doc: {
          name: newRegion.value.name.trim(),
          description: newRegion.value.description || '',
        },
      },
    })
    showCreate.value = false
    newRegion.value = { id: '', name: '', description: '' }
    await refresh()
  } catch (e: unknown) {
    const err = e as { data?: { statusMessage?: string } }
    error.value = err.data?.statusMessage ?? 'Create failed'
  } finally {
    creating.value = false
  }
}
</script>

<template>
  <div class="space-y-2">
    <div class="toolbar">
      <UiButton variant="primary" size="sm" @click="showCreate = true">New region…</UiButton>
      <span class="divider" />
      <span class="text-dim">World regions. Open a region for floor palette and zones; Map shows its room grid.</span>
    </div>

    <div class="listview-box">
      <table class="listview">
        <thead>
          <tr>
            <th>Region</th>
            <th>Name</th>
            <th>Theme</th>
            <th class="w-16">Rooms</th>
            <th class="w-16">Zones</th>
            <th class="w-28"></th>
          </tr>
        </thead>
        <tbody>
          <tr v-if="!regions.length">
            <td colspan="6" class="text-center text-dim py-3">No regions yet. Use New region… to create one.</td>
          </tr>
          <tr v-for="r in regions" :key="r.id">
            <td class="font-mono">{{ r.id }}</td>
            <td>{{ r.name }}</td>
            <td class="text-dim">{{ r.theme }}</td>
            <td>{{ r.rooms }}</td>
            <td>{{ r.zones }}</td>
            <td class="text-right whitespace-nowrap">
              <NuxtLink class="btn-link mr-4" :to="`/entities/region/${encodeURIComponent(r.id)}`">Open</NuxtLink>
              <NuxtLink class="btn-link" :to="`/world/regions/${encodeURIComponent(r.id)}/map`">Map</NuxtLink>
            </td>
          </tr>
        </tbody>
      </table>
    </div>

    <UiDialog v-if="showCreate" title="New region" width="520px" @close="showCreate = false">
      <form class="dialog-body flex-col" @submit.prevent="createRegion">
        <p v-if="error" class="notice notice-error">{{ error }}</p>
        <div class="grid grid-cols-[140px_1fr] gap-2 items-center">
          <label class="font-mono" for="new-region-id">id <span class="text-dim">(slug, e.g. floor1)</span></label>
          <input id="new-region-id" v-model="newRegion.id" placeholder="floor1" class="font-mono" />
        </div>
        <div class="grid grid-cols-[140px_1fr] gap-2 items-center">
          <label class="font-mono" for="new-region-name">name</label>
          <input id="new-region-name" v-model="newRegion.name" placeholder="Floor 1 — Dungeon" />
        </div>
        <div class="grid grid-cols-[140px_1fr] gap-2 items-start">
          <label class="font-mono" for="new-region-description">description</label>
          <textarea id="new-region-description" v-model="newRegion.description" rows="2"></textarea>
        </div>
        <div class="dialog-actions">
          <UiButton size="sm" @click="showCreate = false">Cancel</UiButton>
          <UiButton
            size="sm"
            variant="primary"
            type="submit"
            :disabled="creating || !newRegion.id.trim() || !newRegion.name.trim()"
          >{{ creating ? 'Creating…' : 'Create region' }}</UiButton>
        </div>
      </form>
    </UiDialog>
  </div>
</template>
