export interface AdminUser {
  id: number
  username: string
  email: string | null
}

interface MeResponse {
  user: AdminUser | null
  needsSetup: boolean
  setupBlocked: string
  tableMissing: boolean
}

export function useAuth() {
  const user = useState<AdminUser | null>('admin-user', () => null)
  const expired = useState<boolean>('admin-expired', () => false)
  const expiredName = useState<string>('admin-expired-name', () => '')
  const needsSetup = useState<boolean>('admin-needs-setup', () => false)
  const setupBlocked = useState<string>('admin-setup-blocked', () => '')
  const tableMissing = useState<boolean>('admin-table-missing', () => false)
  const loaded = useState<boolean>('admin-loaded', () => false)
  const lastCheck = useState<number>('admin-last-check', () => 0)

  const RECHECK_MS = 60_000

  function apply(res: MeResponse) {
    if (user.value && !res.user) {
      expiredName.value = user.value.username
      expired.value = true
    } else if (res.user) {
      expired.value = false
    }
    user.value = res.user
    needsSetup.value = res.needsSetup
    setupBlocked.value = res.setupBlocked
    tableMissing.value = res.tableMissing
  }

  async function load(force = false) {
    if (loaded.value && !force) return
    if (force && Date.now() - lastCheck.value < RECHECK_MS) return
    try {
      const requestFetch = import.meta.server ? useRequestFetch() : $fetch
      apply(await requestFetch<MeResponse>('/api/auth/me'))
      loaded.value = true
      lastCheck.value = Date.now()
    } catch {
      loaded.value = false
    }
  }

  async function login(username: string, password: string) {
    const res = await $fetch<{ user: AdminUser }>('/api/auth/login', { method: 'POST', body: { username, password } })
    user.value = res.user
    expired.value = false
    needsSetup.value = false
    loaded.value = true
    lastCheck.value = Date.now()
  }

  async function setup(input: { token: string; username: string; password: string; email: string }) {
    const res = await $fetch<{ user: AdminUser }>('/api/auth/setup', { method: 'POST', body: input })
    user.value = res.user
    expired.value = false
    needsSetup.value = false
    loaded.value = true
    lastCheck.value = Date.now()
  }

  async function logout() {
    await $fetch('/api/auth/logout', { method: 'POST' }).catch(() => {})
    user.value = null
    expired.value = false
    lastCheck.value = Date.now()
  }

  return { user, expired, expiredName, needsSetup, setupBlocked, tableMissing, loaded, load, login, setup, logout }
}

export function safeRedirectPath(value: unknown): string {
  return typeof value === 'string' && value.startsWith('/') && !value.startsWith('//') ? value : '/'
}
