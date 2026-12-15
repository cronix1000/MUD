<script setup lang="ts">
import { ENTITY_SCHEMAS } from '~/utils/entitySchemas'

definePageMeta({ layout: 'admin' })

interface Tile {
  label: string
  to: string
  icon?: string
  type?: string
}

const CONTENT_ORDER = [
  'mob', 'item', 'room', 'zone', 'region', 'interactable', 'resource', 'loot_table',
  'dialogue', 'quest', 'recipe', 'skill', 'skill_category',
  'faction', 'class', 'race', 'shop', 'board', 'terrain',
]

const { data } = await useFetch<{ tables: string[] }>('/api/tables')
const playerTables = computed(() => data.value?.tables.filter((t) => t.startsWith('player_')) ?? [])

const contentTypes = Object.keys(ENTITY_SCHEMAS)
  .sort((a, b) => CONTENT_ORDER.indexOf(a) - CONTENT_ORDER.indexOf(b))

const groups = computed<Array<{ title: string; tiles: Tile[] }>>(() => [
  { title: 'World', tiles: [
    { label: 'Overview', to: '/overview', icon: 'chart' },
    { label: 'Regions', to: '/world/regions', icon: 'map' },
    { label: 'Terrain palette', to: '/entities/terrain', icon: 'palette' },
    { label: 'Scripts', to: '/scripts', icon: 'script' },
  ] },
  { title: 'Content', tiles: contentTypes.map((t) => ({ label: ENTITY_SCHEMAS[t]!.label, to: `/entities/${t}`, type: t })) },
  { title: 'System', tiles: [
    { label: 'Users', to: '/users', icon: 'lock' },
    { label: 'Migrations', to: '/_migrate', icon: 'database' },
    { label: 'Snapshots', to: '/snapshots', icon: 'floppy' },
    { label: 'Server console', to: '/console', icon: 'terminal' },
    ...playerTables.value.map((t) => ({ label: t, to: `/${t}`, icon: 'grid' } as Tile)),
  ] },
])
</script>

<template>
  <div class="space-y-3">
    <fieldset v-for="group in groups" :key="group.title">
      <legend>{{ group.title }}</legend>
      <div class="flex flex-wrap">
        <NuxtLink v-for="t in group.tiles" :key="t.to" :to="t.to" class="tile">
          <UiEntityTypeIcon v-if="t.type" :type="t.type" :size="32" />
          <UiIcon v-else :name="t.icon ?? 'document'" :size="32" />
          <span>{{ t.label.replaceAll('_', '_\u200b') }}</span>
        </NuxtLink>
      </div>
    </fieldset>
  </div>
</template>
