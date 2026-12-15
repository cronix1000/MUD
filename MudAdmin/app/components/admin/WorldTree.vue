<script setup lang="ts">
interface TreeRoom { room_id: number; name: string }
interface TreeZone { zone_id: number; name: string; rooms: TreeRoom[] }
interface TreeRegion { id: string; name: string | null; rooms: TreeRoom[]; zones: TreeZone[] }

const route = useRoute()
const { data } = await useFetch<{ regions: TreeRegion[] }>('/api/nav/tree')

const expanded = ref(new Set<string>())
const key = (kind: string, id: string | number) => `${kind}:${id}`

function toggle(k: string) {
  if (expanded.value.has(k)) expanded.value.delete(k)
  else expanded.value.add(k)
}

const roomHref = (region: string, id: number) => `/entities/room/${encodeURIComponent(`${region}::${id}`)}`
const zoneHref = (region: string, id: number) => `/entities/zone/${encodeURIComponent(`${region}::${id}`)}`
const regionHref = (id: string) => `/entities/region/${encodeURIComponent(id)}`
const mapHref = (id: string) => `/world/regions/${encodeURIComponent(id)}/map`

const here = computed(() => route.fullPath.split('?')[0] ?? '')
const isHere = (href: string) => decodeURIComponent(here.value) === decodeURIComponent(href)

watch(here, (path) => {
  const decoded = decodeURIComponent(path)
  const m = /^\/entities\/(room|zone)\/([^:]+)::(\d+)$/.exec(decoded)
  for (const r of data.value?.regions ?? []) {
    if (isHere(regionHref(r.id))) expanded.value.add(key('region', r.id))
    if (!m || m[2] !== r.id) continue
    expanded.value.add(key('region', r.id))
    const needle = Number(m[3])
    const zone = r.zones.find((z) => z.zone_id === needle || (m[1] === 'room' && z.rooms.some((rm) => rm.room_id === needle)))
    if (zone) expanded.value.add(key('zone', `${r.id}::${zone.zone_id}`))
  }
}, { immediate: true })
</script>

<template>
  <div>
    <div v-for="r in data?.regions ?? []" :key="r.id">
      <div class="tree-row" :class="{ 'is-active': isHere(regionHref(r.id)) }">
        <button
          type="button"
          class="tree-box"
          :class="{ 'is-open': expanded.has(key('region', r.id)) }"
          :aria-expanded="expanded.has(key('region', r.id))"
          @click="toggle(key('region', r.id))"
        />
        <UiIcon :name="expanded.has(key('region', r.id)) ? 'folderOpen' : 'folder'" :size="16" class="tree-icon" />
        <NuxtLink :to="regionHref(r.id)" class="tree-link" :title="r.name ?? r.id">{{ r.id }}</NuxtLink>
        <span class="text-dim">{{ r.rooms.length + r.zones.reduce((n, z) => n + z.rooms.length, 0) }}</span>
        <NuxtLink :to="mapHref(r.id)" class="tree-link pl-2" title="Open region map">map</NuxtLink>
      </div>

      <div v-if="expanded.has(key('region', r.id))" class="tree-children">
        <NuxtLink
          v-for="rm in r.rooms"
          :key="rm.room_id"
          :to="roomHref(r.id, rm.room_id)"
          class="tree-row"
          :class="{ 'is-active': isHere(roomHref(r.id, rm.room_id)) }"
        >
          <span class="tree-gutter" />
          <UiIcon name="document" :size="16" class="tree-icon" />
          <span class="tree-label font-mono flex-none mr-1">#{{ rm.room_id }}</span>
          <span class="tree-label" :title="rm.name">{{ rm.name }}</span>
        </NuxtLink>

        <div v-for="z in r.zones" :key="z.zone_id">
          <div class="tree-row" :class="{ 'is-active': isHere(zoneHref(r.id, z.zone_id)) }">
            <button
              type="button"
              class="tree-box"
              :class="{ 'is-open': expanded.has(key('zone', `${r.id}::${z.zone_id}`)) }"
              :aria-expanded="expanded.has(key('zone', `${r.id}::${z.zone_id}`))"
              @click="toggle(key('zone', `${r.id}::${z.zone_id}`))"
            />
            <UiIcon :name="expanded.has(key('zone', `${r.id}::${z.zone_id}`)) ? 'folderOpen' : 'folder'" :size="16" class="tree-icon" />
            <NuxtLink :to="zoneHref(r.id, z.zone_id)" class="tree-link" :title="z.name || `zone ${z.zone_id}`">{{ z.name || `zone ${z.zone_id}` }}</NuxtLink>
            <span class="text-dim">{{ z.rooms.length }}</span>
          </div>
          <div v-if="expanded.has(key('zone', `${r.id}::${z.zone_id}`))" class="tree-children">
            <NuxtLink
              v-for="rm in z.rooms"
              :key="rm.room_id"
              :to="roomHref(r.id, rm.room_id)"
              class="tree-row"
              :class="{ 'is-active': isHere(roomHref(r.id, rm.room_id)) }"
            >
              <span class="tree-gutter" />
              <UiIcon name="document" :size="16" class="tree-icon" />
              <span class="tree-label font-mono">#{{ rm.room_id }}</span>
              <span class="tree-label" :title="rm.name">{{ rm.name }}</span>
            </NuxtLink>
            <div v-if="!z.rooms.length" class="tree-row text-dim"><span class="tree-gutter" /><span class="tree-label">no rooms</span></div>
          </div>
        </div>

        <div v-if="!r.rooms.length && !r.zones.length" class="tree-row text-dim">
          <span class="tree-gutter" />
          <span class="tree-label">no rooms</span>
        </div>
      </div>
    </div>
    <div v-if="!data?.regions.length" class="tree-row text-dim px-2">No regions yet.</div>
  </div>
</template>
