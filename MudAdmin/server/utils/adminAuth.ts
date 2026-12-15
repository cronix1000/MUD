import { randomBytes } from 'node:crypto'
import { clearSession, createError, getRequestIP, getRequestURL, getSession, updateSession } from 'h3'
import type { H3Event, SessionConfig } from 'h3'
import { getPool } from './db'
import { USERS_TABLE_SQL } from './migrate'
import { hashPassword } from './password'

export interface SignedInUser {
  id: number
  username: string
  email: string | null
}

export interface UserAccount extends SignedInUser {
  is_admin: boolean
  created_at: string | null
  last_login_at: string | null
}

export interface UserRecord {
  id: string | number
  username: string
  password_hash: string
  email: string | null
  is_admin: boolean
  session_version: number
  created_at: string | null
  last_login_at: string | null
}

interface UserSession {
  uid?: number
  v?: number
}

const TABLE = 'players.users'
const COLUMNS = 'id, username, password_hash, email, is_admin, session_version, created_at, last_login_at'
const SESSION_COOKIE = 'mud_admin_session'
const DEFAULT_SESSION_HOURS = 12
const FAILURE_WINDOW_MS = 15 * 60_000
const MAX_FAILURES = 10

const failures = new Map<string, { count: number; resetAt: number }>()
let fallbackSecret: string | null = null
let warnedAboutSecret = false

function sessionSecret(): string {
  const configured = process.env.MUD_ADMIN_SESSION_SECRET?.trim() ?? ''
  if (configured.length >= 32) return configured
  fallbackSecret ??= randomBytes(32).toString('hex')
  if (!warnedAboutSecret) {
    warnedAboutSecret = true
    console.warn('[auth] MUD_ADMIN_SESSION_SECRET is unset or shorter than 32 characters; using a random secret, so everyone is signed out whenever the admin server restarts.')
  }
  return fallbackSecret
}

function sessionHours(): number {
  const hours = Number(process.env.MUD_ADMIN_SESSION_HOURS)
  return Number.isFinite(hours) && hours > 0 && hours <= 24 * 30 ? hours : DEFAULT_SESSION_HOURS
}

function adminSessionConfig(event: H3Event): SessionConfig {
  return {
    name: SESSION_COOKIE,
    password: sessionSecret(),
    maxAge: Math.round(sessionHours() * 60 * 60),
    cookie: {
      httpOnly: true,
      sameSite: 'lax',
      secure: getRequestURL(event).protocol === 'https:',
      path: '/',
    },
    sessionHeader: false,
  }
}

let ensureTable: Promise<boolean> | null = null

export async function usersTableReady(): Promise<boolean> {
  const res = await getPool().query<{ ready: boolean }>('select to_regclass($1) is not null as ready', [TABLE]).catch(() => null)
  if (!res) return false
  if (res.rows[0]?.ready === true) return true
  ensureTable ??= getPool().query(USERS_TABLE_SQL).then(() => true, () => false)
  return ensureTable
}

function toSignedIn(row: UserRecord): SignedInUser {
  return { id: Number(row.id), username: row.username, email: row.email ?? null }
}

function toAccount(row: UserRecord): UserAccount {
  return {
    ...toSignedIn(row),
    is_admin: row.is_admin === true,
    created_at: row.created_at ? new Date(row.created_at).toISOString() : null,
    last_login_at: row.last_login_at ? new Date(row.last_login_at).toISOString() : null,
  }
}

export async function countAdmins(): Promise<number> {
  const res = await getPool().query<{ n: number }>(`select count(*)::int as n from ${TABLE} where is_admin`)
  return Number(res.rows[0]?.n ?? 0)
}

export async function countUsers(): Promise<number> {
  const res = await getPool().query<{ n: number }>(`select count(*)::int as n from ${TABLE}`)
  return Number(res.rows[0]?.n ?? 0)
}

export async function findUserByUsername(username: string): Promise<UserRecord | null> {
  const res = await getPool().query<UserRecord>(`select ${COLUMNS} from ${TABLE} where username_lower = lower($1)`, [username])
  return res.rows[0] ?? null
}

export async function findUserById(id: number): Promise<UserRecord | null> {
  const res = await getPool().query<UserRecord>(`select ${COLUMNS} from ${TABLE} where id = $1`, [id])
  return res.rows[0] ?? null
}

export async function listUsers(): Promise<UserAccount[]> {
  const res = await getPool().query<UserRecord>(`select ${COLUMNS} from ${TABLE} order by is_admin desc, username_lower asc`)
  return res.rows.map(toAccount)
}

export async function createUser(input: { username: string; password: string; email: string | null; isAdmin: boolean }): Promise<UserRecord> {
  const passwordHash = await hashPassword(input.password)
  const res = await getPool().query<UserRecord>(
    `insert into ${TABLE} (username, username_lower, password_hash, email, is_admin)
     values ($1, lower($1), $2, $3, $4)
     returning ${COLUMNS}`,
    [input.username, passwordHash, input.email, input.isAdmin],
  ).catch((e: unknown) => {
    if ((e as { code?: string })?.code === '23505') {
      throw createError({ statusCode: 409, statusMessage: 'That user name is already taken.' })
    }
    throw e
  })
  return res.rows[0]!
}

export async function setUserPassword(id: number, password: string): Promise<void> {
  const passwordHash = await hashPassword(password)
  await getPool().query(
    `update ${TABLE} set password_hash = $2, session_version = session_version + 1, updated_at = now() where id = $1`,
    [id, passwordHash],
  )
}

export async function setUserEmail(id: number, email: string | null): Promise<void> {
  await getPool().query(`update ${TABLE} set email = $2, updated_at = now() where id = $1`, [id, email])
}

export async function setUserAdmin(id: number, isAdmin: boolean): Promise<void> {
  await getPool().query(
    `update ${TABLE} set is_admin = $2, session_version = session_version + 1, updated_at = now() where id = $1`,
    [id, isAdmin],
  )
}

export async function touchUserLogin(id: number): Promise<void> {
  await getPool().query(`update ${TABLE} set last_login_at = now() where id = $1`, [id]).catch(() => {})
}

export async function deleteUser(id: number): Promise<boolean> {
  const res = await getPool().query(`delete from ${TABLE} where id = $1`, [id])
  return (res.rowCount ?? 0) > 0
}

async function readSession(event: H3Event): Promise<UserSession | null> {
  try {
    const session = await getSession<UserSession>(event, adminSessionConfig(event))
    return session?.data ?? null
  } catch {
    return null
  }
}

export async function currentAdmin(event: H3Event): Promise<SignedInUser | null> {
  if (event.context.admin !== undefined) return event.context.admin as SignedInUser | null
  let admin: SignedInUser | null = null
  const data = await readSession(event)
  if (data && Number.isInteger(data.uid) && Number.isInteger(data.v)) {
    const row = await findUserById(data.uid!).catch(() => null)
    if (row && row.is_admin === true && Number(row.session_version) === data.v) admin = toSignedIn(row)
  }
  event.context.admin = admin
  return admin
}

export async function startAdminSession(event: H3Event, row: UserRecord): Promise<SignedInUser> {
  if (row.is_admin !== true) throw createError({ statusCode: 403, statusMessage: 'This account cannot open the admin tools.' })
  const user = toSignedIn(row)
  await updateSession(event, adminSessionConfig(event), { uid: user.id, v: Number(row.session_version) })
  event.context.admin = user
  return user
}

export async function endAdminSession(event: H3Event): Promise<void> {
  await clearSession(event, adminSessionConfig(event))
  event.context.admin = null
}

export async function requireAdmin(event: H3Event): Promise<SignedInUser> {
  const admin = await currentAdmin(event)
  if (!admin) throw createError({ statusCode: 401, statusMessage: 'Not signed in' })
  return admin
}

function attemptKey(event: H3Event, subject: string): string {
  return `${getRequestIP(event, { xForwardedFor: true }) ?? 'unknown'}|${subject.toLowerCase()}`
}

export function loginWaitSeconds(event: H3Event, subject: string): number {
  const key = attemptKey(event, subject)
  const entry = failures.get(key)
  if (!entry || entry.count < MAX_FAILURES) return 0
  const remaining = Math.ceil((entry.resetAt - Date.now()) / 1000)
  if (remaining <= 0) {
    failures.delete(key)
    return 0
  }
  return remaining
}

export function recordLoginFailure(event: H3Event, subject: string): void {
  const now = Date.now()
  if (failures.size >= 1000) {
    for (const [key, entry] of failures) {
      if (entry.resetAt <= now) failures.delete(key)
    }
  }
  const key = attemptKey(event, subject)
  const entry = failures.get(key)
  if (!entry || entry.resetAt <= now) failures.set(key, { count: 1, resetAt: now + FAILURE_WINDOW_MS })
  else entry.count++
}

export function clearLoginFailures(event: H3Event, subject: string): void {
  failures.delete(attemptKey(event, subject))
}
