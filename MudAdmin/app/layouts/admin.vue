<script setup lang="ts">
import { confirmLeave, registerLeaveConfirm } from '~/composables/useDirtyGuard'
import type { LeaveConfirmOptions } from '~/composables/useDirtyGuard'
import { ENTITY_SCHEMAS } from '~/utils/entitySchemas'
import { isWikiEntityType } from '~/utils/wikiParser'

const route = useRoute()
const { data: tablesData, error: tablesError } = await useFetch<{ tables: string[] }>('/api/tables')
const statusText = useState<string>('status-text', () => '')
const confirmRef = ref<{ ask: (opts: LeaveConfirmOptions) => Promise<boolean> } | null>(null)
const auth = useAuth()

const reauthPassword = ref('')
const reauthError = ref<string | null>(null)
const reauthBusy = ref(false)

async function logOff() {
  if (!(await confirmLeave())) return
  await auth.logout()
  await navigateTo('/login', { replace: true })
}

async function signInAgain() {
  if (reauthBusy.value) return
  reauthBusy.value = true
  reauthError.value = null
  try {
    await auth.login(auth.expiredName.value, reauthPassword.value)
    reauthPassword.value = ''
  } catch (e: unknown) {
    const err = e as { data?: { statusMessage?: string }; message?: string }
    reauthError.value = err.data?.statusMessage ?? err.message ?? 'Could not sign in.'
    reauthPassword.value = ''
  } finally {
    reauthBusy.value = false
  }
}

let sessionTimer = 0
function checkSession() {
  if (document.visibilityState === 'visible') auth.load(true)
}

if (import.meta.client) {
  useRouter().beforeEach(() => confirmLeave())
}

onMounted(() => {
  registerLeaveConfirm((opts) => confirmRef.value?.ask(opts) ?? Promise.resolve(true))
  sessionTimer = window.setInterval(checkSession, 60_000)
  document.addEventListener('visibilitychange', checkSession)
})

onBeforeUnmount(() => {
  window.clearInterval(sessionTimer)
  document.removeEventListener('visibilitychange', checkSession)
})
const current = computed(() => route.path.split('/').filter(Boolean).map((x) => decodeURIComponent(x)))

const CONTENT_ORDER = [
  'mob', 'item', 'room', 'zone', 'region', 'interactable', 'resource', 'loot_table',
  'dialogue', 'quest', 'recipe', 'skill', 'skill_category',
  'faction', 'class', 'race', 'shop', 'board', 'terrain',
]

interface NavItem {
  label: string
  to: string
  icon?: string
  type?: string
  mono?: boolean
  match: () => boolean
}

const at = (path: string) => `/${current.value.join('/')}` === path
const atEntity = (type: string) => current.value[0] === 'entities' && current.value[1] === type

const worldItems = computed<NavItem[]>(() => [
  { label: 'Dashboard', to: '/', icon: 'computer', match: () => current.value.length === 0 },
  { label: 'Overview', to: '/overview', icon: 'chart', match: () => at('/overview') },
  { label: 'Regions', to: '/world/regions', icon: 'map', match: () => current.value[0] === 'world' },
  { label: 'Terrain palette', to: '/entities/terrain', icon: 'palette', match: () => atEntity('terrain') },
  { label: 'Scripts', to: '/scripts', icon: 'script', match: () => at('/scripts') },
])

const contentItems = computed<NavItem[]>(() => {
  const known = Object.keys(ENTITY_SCHEMAS)
  const ordered = CONTENT_ORDER.filter((t) => known.includes(t))
  return ordered
    .concat(known.filter((t) => !ordered.includes(t)))
    .filter((t) => t !== 'terrain')
    .map((t) => ({ label: ENTITY_SCHEMAS[t]!.label, to: `/entities/${t}`, type: t, match: () => atEntity(t) }))
})

const systemItems = computed<NavItem[]>(() => [
  { label: 'Users', to: '/users', icon: 'lock', match: () => at('/users') },
  { label: 'Release', to: '/release', icon: 'box', match: () => at('/release') },
  { label: 'Migrations', to: '/_migrate', icon: 'database', match: () => at('/_migrate') },
  { label: 'Snapshots', to: '/snapshots', icon: 'floppy', match: () => at('/snapshots') },
  { label: 'Server console', to: '/console', icon: 'terminal', match: () => at('/console') },
])

const playerTables = computed<NavItem[]>(() => (tablesData.value?.tables ?? [])
  .filter((x) => x.startsWith('player_'))
  .map((t) => ({ label: t, to: `/${t}`, icon: 'grid', mono: true, match: () => at(`/${t}`) })))

const open = ref(new Set(['world', 'content', 'tree']))

function toggle(section: string) {
  if (open.value.has(section)) open.value.delete(section)
  else open.value.add(section)
}

const pageTitle = computed(() => {
  const [a, b, c] = current.value
  if (!a) return ''
  if (a === 'entities' && b && isWikiEntityType(b) && ENTITY_SCHEMAS[b]) {
    const schema = ENTITY_SCHEMAS[b]!
    return c ? `${schema.singular}: ${c}` : schema.label
  }
  if (a === 'world' && b === 'regions') return c && c !== 'map' ? `Region map: ${c}` : 'Regions'
  const titles: Record<string, string> = {
    overview: 'Overview',
    users: 'Users',
    scripts: 'Scripts',
    release: 'Release',
    snapshots: 'Snapshots',
    console: 'Server console',
    _migrate: 'Migrations',
  }
  return titles[a] ?? a
})
</script>

<template>
  <div class="desktop">
    <div class="app">
      <div class="app-title win-title">
        <UiIcon name="computer" :size="16" />
        <span>MudAdmin{{ pageTitle ? ` — ${pageTitle}` : '' }}</span>
      </div>

      <div class="app-body">
        <aside class="app-side">
          <div class="side-head font-bold">All Items</div>
          <nav class="tree">
            <div class="tree-row">
              <button type="button" class="tree-box" :class="{ 'is-open': open.has('world') }" aria-expanded="true" @click="toggle('world')" />
              <UiIcon name="globe" :size="16" class="tree-icon" />
              <span class="tree-label font-bold">World</span>
            </div>
            <div v-if="open.has('world')" class="tree-children">
              <NuxtLink v-for="item in worldItems" :key="item.to" :to="item.to" class="tree-row" :class="{ 'is-active': item.match() }">
                <span class="tree-gutter" />
                <UiIcon :name="item.icon ?? 'document'" :size="16" class="tree-icon" />
                <span class="tree-label">{{ item.label }}</span>
              </NuxtLink>
            </div>

            <div class="tree-row">
              <button type="button" class="tree-box" :class="{ 'is-open': open.has('content') }" aria-expanded="true" @click="toggle('content')" />
              <UiIcon name="folder" :size="16" class="tree-icon" />
              <span class="tree-label font-bold">Content</span>
            </div>
            <div v-if="open.has('content')" class="tree-children">
              <NuxtLink v-for="item in contentItems" :key="item.to" :to="item.to" class="tree-row" :class="{ 'is-active': item.match() }">
                <span class="tree-gutter" />
                <UiEntityTypeIcon :type="item.type!" class="tree-icon" />
                <span class="tree-label">{{ item.label }}</span>
              </NuxtLink>
            </div>

            <div class="tree-row">
              <button type="button" class="tree-box" :class="{ 'is-open': open.has('tree') }" aria-expanded="true" @click="toggle('tree')" />
              <UiIcon name="tree" :size="16" class="tree-icon" />
              <span class="tree-label font-bold">World tree</span>
            </div>
            <div v-if="open.has('tree')" class="tree-children">
              <AdminWorldTree />
            </div>

            <div class="tree-row">
              <button type="button" class="tree-box" :class="{ 'is-open': open.has('system') }" :aria-expanded="open.has('system')" @click="toggle('system')" />
              <UiIcon name="gear" :size="16" class="tree-icon" />
              <span class="tree-label font-bold">System</span>
            </div>
            <div v-if="open.has('system')" class="tree-children">
              <NuxtLink v-for="item in systemItems" :key="item.to" :to="item.to" class="tree-row" :class="{ 'is-active': item.match() }">
                <span class="tree-gutter" />
                <UiIcon :name="item.icon ?? 'document'" :size="16" class="tree-icon" />
                <span class="tree-label">{{ item.label }}</span>
              </NuxtLink>
              <div class="tree-row text-dim">
                <span class="tree-gutter" />
                <span class="tree-label">Player tables</span>
              </div>
              <NuxtLink v-for="item in playerTables" :key="item.to" :to="item.to" class="tree-row" :class="{ 'is-active': item.match() }">
                <span class="tree-gutter" />
                <UiIcon :name="item.icon ?? 'document'" :size="16" class="tree-icon" />
                <span class="tree-label" :class="{ 'font-mono': item.mono }">{{ item.label }}</span>
              </NuxtLink>
            </div>
          </nav>
        </aside>

        <div class="splitter" />

        <main class="app-main">
          <div class="page">
            <slot />
          </div>
        </main>
      </div>

      <div class="statusbar">
        <div class="statusbar-cell">{{ statusText || 'Ready' }}</div>
        <div class="statusbar-cell statusbar-cell-fixed flex items-center gap-2">
          <span v-if="auth.expired.value" class="text-error">Session ended</span>
          <span v-else>Signed in as <span class="font-bold">{{ auth.user.value?.username ?? '' }}</span></span>
          <button type="button" class="btn-link" @click="logOff">Log off</button>
        </div>
        <div class="statusbar-cell statusbar-cell-fixed" :class="tablesError ? 'text-error' : ''">
          {{ tablesError ? 'Database unreachable' : 'Database connected' }}
        </div>
      </div>
    </div>

    <UiToast />
    <UiConfirmDialog ref="confirmRef" />

    <UiDialog v-if="auth.expired.value" title="Session ended" icon="lock" width="440px" :closable="false">
      <form class="dialog-body flex-col gap-2" @submit.prevent="signInAgain">
        <div class="flex gap-3 items-start">
          <UiIcon name="key" :size="32" class="shrink-0" />
          <p>
            You are no longer signed in as <span class="font-bold">{{ auth.expiredName.value }}</span
            >. Enter your password to keep working on this page. Nothing you have typed here is lost.
          </p>
        </div>
        <div class="grid grid-cols-[124px_1fr] gap-x-3 items-center">
          <label for="reauth-password">Password</label>
          <input id="reauth-password" v-model="reauthPassword" type="password" autocomplete="current-password" :disabled="reauthBusy" />
        </div>
        <p v-if="reauthError" class="notice notice-error">{{ reauthError }}</p>
        <div class="dialog-actions">
          <UiButton size="sm" class="mr-auto" :disabled="reauthBusy" @click="logOff">Log off</UiButton>
          <UiButton size="sm" variant="primary" type="submit" :loading="reauthBusy">Sign in</UiButton>
        </div>
      </form>
    </UiDialog>
  </div>
</template>
