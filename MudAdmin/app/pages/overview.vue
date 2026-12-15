<script setup lang="ts">
definePageMeta({ layout: 'admin' })

interface Stats {
  regions: number
  rooms: number
  exits: number
  spawns: number
  mobs: number
  npc_mobs: number
  items: number
  interactables: number
  loot_tables: number
  skills: number
  quests: number
  recipes: number
  dialogues: number
  players: number
}

const { data: stats, refresh: refreshStats } = await useFetch<Stats>('/api/overview/stats')
const { data: regionsData } = await useFetch<{ rows: Array<{ entity_id: string; doc: { name?: string } }> }>('/api/entities/region', { query: { limit: 500 } })

const regions = computed(() =>
  (regionsData.value?.rows ?? []).map((r) => ({ id: r.entity_id, name: String(r.doc.name ?? '') })),
)

const totals = computed(() => [
  { label: 'Regions', value: stats.value?.regions ?? 0, to: '/world/regions' },
  { label: 'Rooms', value: stats.value?.rooms ?? 0, to: '/entities/room' },
  { label: 'Exits', value: stats.value?.exits ?? 0, to: '' },
  { label: 'Spawns', value: stats.value?.spawns ?? 0, to: '' },
  { label: 'Mobs', value: stats.value?.mobs ?? 0, to: '/entities/mob' },
  { label: 'NPCs', value: stats.value?.npc_mobs ?? 0, to: '' },
  { label: 'Items', value: stats.value?.items ?? 0, to: '/entities/item' },
  { label: 'Interactables', value: stats.value?.interactables ?? 0, to: '/entities/interactable' },
  { label: 'Loot tables', value: stats.value?.loot_tables ?? 0, to: '/entities/loot_table' },
  { label: 'Skills', value: stats.value?.skills ?? 0, to: '/entities/skill' },
  { label: 'Quests', value: stats.value?.quests ?? 0, to: '/entities/quest' },
  { label: 'Recipes', value: stats.value?.recipes ?? 0, to: '/entities/recipe' },
  { label: 'Dialogues', value: stats.value?.dialogues ?? 0, to: '/entities/dialogue' },
  { label: 'Players', value: stats.value?.players ?? 0, to: '/player_players' },
])

const showAddRoom = ref(false)
</script>

<template>
  <div class="space-y-3">
    <div class="toolbar">
      <UiButton variant="primary" @click="showAddRoom = true">Add room</UiButton>
      <UiButton @click="refreshStats()">Refresh</UiButton>
    </div>

    <AdminAddRoomModal
      v-if="showAddRoom"
      @close="showAddRoom = false"
      @created="async () => { showAddRoom = false; await refreshStats() }"
    />

    <fieldset>
      <legend>World snapshot</legend>
      <div class="listview-box">
        <table class="listview">
          <thead>
            <tr>
              <th>Item</th>
              <th>Count</th>
              <th></th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="s in totals" :key="s.label">
              <td>{{ s.label }}</td>
              <td class="font-mono w-24">{{ s.value }}</td>
              <td class="w-24">
                <NuxtLink v-if="s.to" :to="s.to" class="btn-link">Open</NuxtLink>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </fieldset>

    <fieldset>
      <legend>Regions ({{ regions.length }})</legend>
      <div v-if="!regions.length" class="text-dim">
        No regions yet. Create one on the <NuxtLink to="/world/regions" class="btn-link">Regions page</NuxtLink>.
      </div>
      <div v-else class="listview-box">
        <table class="listview">
          <thead>
            <tr>
              <th>Region</th>
              <th>Name</th>
              <th></th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="r in regions" :key="r.id">
              <td class="font-mono">
                <NuxtLink :to="`/entities/region/${encodeURIComponent(r.id)}`" class="btn-link">{{ r.id }}</NuxtLink>
              </td>
              <td>{{ r.name }}</td>
              <td class="w-24"><NuxtLink :to="`/world/regions/${encodeURIComponent(r.id)}/map`" class="btn-link">Map</NuxtLink></td>
            </tr>
          </tbody>
        </table>
      </div>
    </fieldset>
  </div>
</template>
