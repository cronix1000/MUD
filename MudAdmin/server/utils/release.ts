import { resolve } from 'node:path'
import pg from 'pg'
import { createError } from 'h3'
import { getPool } from './db'
import {
  ensureMigrationsTableOn,
  ensureSchemasOn,
  getPendingMigrationsOn,
  runMigrationsOn,
  runPgDumpTo,
  snapshotsDir,
  type Migration,
  type RunResult,
} from './migrate'

export interface ReleaseRecord {
  version: number
  note: string | null
  released_by: string | null
  released_at: string
}

export interface EntityDiff {
  added: number
  changed: number
  removed: number
}

export interface ReleaseStatus {
  configured: boolean
  prod: {
    reachable: boolean
    error: string | null
    latest: ReleaseRecord | null
    pendingMigrations: Array<{ version: number; name: string }>
    history: ReleaseRecord[]
  } | null
  beta: {
    latest: ReleaseRecord | null
    entityCount: number
  }
  diff: EntityDiff
}

export interface ReleaseRunResult {
  version: number
  note: string | null
  releasedBy: string | null
  releasedAt: string
  entityCount: number
  backup: string
  migrations: RunResult['results']
}

export interface SyncResult {
  entityCount: number
  backup: string
  releasesCopied: number
  migrations: RunResult['results']
}

interface EntityRow {
  entity_type: string
  entity_id: string
  doc: Record<string, unknown>
  parent_id: string | null
  mod_origin: string | null
  updated_at: Date
}

let _prodPool: pg.Pool | null = null

export function isReleaseConfigured(): boolean {
  return Boolean(process.env.MUD_DATABASE_URL_PROD)
}

function prodDatabaseUrl(): string {
  const url = process.env.MUD_DATABASE_URL_PROD
  if (!url) {
    throw createError({
      statusCode: 503,
      statusMessage: 'Releases are not configured: set MUD_DATABASE_URL_PROD (the production database URL)',
    })
  }
  return url
}

export function getProdPool(): pg.Pool {
  if (_prodPool) return _prodPool
  _prodPool = new pg.Pool({ connectionString: prodDatabaseUrl() })
  _prodPool.on('connect', (client) => {
    client.query('SET search_path TO world, players, _meta, public').catch((err: unknown) => {
      console.error('[release] failed to set search_path on prod:', err)
    })
  })
  return _prodPool
}

export async function closeProdPool(): Promise<void> {
  if (_prodPool) {
    await _prodPool.end()
    _prodPool = null
  }
}

async function latestRelease(pool: pg.Pool): Promise<ReleaseRecord | null> {
  try {
    const res = await pool.query<ReleaseRecord>(
      `SELECT version, note, released_by, released_at FROM _meta._releases ORDER BY id DESC LIMIT 1`,
    )
    return res.rows[0] ?? null
  } catch {
    return null
  }
}

async function releaseHistory(pool: pg.Pool, limit = 20): Promise<ReleaseRecord[]> {
  try {
    const res = await pool.query<ReleaseRecord>(
      `SELECT version, note, released_by, released_at FROM _meta._releases ORDER BY id DESC LIMIT $1`,
      [limit],
    )
    return res.rows
  } catch {
    return []
  }
}

async function pendingMigrationsFor(pool: pg.Pool): Promise<Migration[]> {
  const client = await pool.connect()
  try {
    await ensureSchemasOn(client)
    await ensureMigrationsTableOn(client)
    return await getPendingMigrationsOn(client)
  } finally {
    client.release()
  }
}

async function fetchEntityHashes(pool: pg.Pool): Promise<Map<string, string>> {
  const res = await pool.query<{ k: string; h: string }>(
    `SELECT entity_type || '/' || entity_id AS k, md5(coalesce(parent_id, '') || '|' || doc::text) AS h
       FROM world.entities`,
  )
  return new Map(res.rows.map((r) => [r.k, r.h]))
}

function diffEntities(beta: Map<string, string>, prod: Map<string, string>): EntityDiff {
  let added = 0
  let changed = 0
  for (const [key, hash] of beta) {
    const other = prod.get(key)
    if (other === undefined) added++
    else if (other !== hash) changed++
  }
  let removed = 0
  for (const key of prod.keys()) {
    if (!beta.has(key)) removed++
  }
  return { added, changed, removed }
}

export async function releaseStatus(): Promise<ReleaseStatus> {
  const betaPool = getPool()
  const betaLatest = await latestRelease(betaPool)
  const betaHashes = await fetchEntityHashes(betaPool)
  const beta = { latest: betaLatest, entityCount: betaHashes.size }

  if (!isReleaseConfigured()) {
    return { configured: false, prod: null, beta, diff: { added: 0, changed: 0, removed: 0 } }
  }

  try {
    const prodPool = getProdPool()
    const prodHashes = await fetchEntityHashes(prodPool)
    const pending = await pendingMigrationsFor(prodPool)
    return {
      configured: true,
      prod: {
        reachable: true,
        error: null,
        latest: await latestRelease(prodPool),
        pendingMigrations: pending.map((m) => ({ version: m.version, name: m.name })),
        history: await releaseHistory(prodPool),
      },
      beta,
      diff: diffEntities(betaHashes, prodHashes),
    }
  } catch (e: unknown) {
    return {
      configured: true,
      prod: {
        reachable: false,
        error: e instanceof Error ? e.message : String(e),
        latest: null,
        pendingMigrations: [],
        history: [],
      },
      beta,
      diff: { added: 0, changed: 0, removed: 0 },
    }
  }
}

async function fetchAllEntities(pool: pg.Pool): Promise<EntityRow[]> {
  const res = await pool.query<EntityRow>(
    `SELECT entity_type, entity_id, doc, parent_id, mod_origin, updated_at FROM world.entities`,
  )
  return res.rows
}

const INSERT_CHUNK = 50

async function replaceEntities(client: pg.PoolClient, rows: EntityRow[]): Promise<void> {
  await client.query('DELETE FROM world.entities')
  for (let offset = 0; offset < rows.length; offset += INSERT_CHUNK) {
    const chunk = rows.slice(offset, offset + INSERT_CHUNK)
    const params: unknown[] = []
    const tuples = chunk.map((row, i) => {
      const base = i * 6
      params.push(row.entity_type, row.entity_id, JSON.stringify(row.doc), row.parent_id, row.mod_origin, row.updated_at)
      return `($${base + 1}, $${base + 2}, $${base + 3}::jsonb, $${base + 4}, $${base + 5}, $${base + 6})`
    })
    await client.query(
      `INSERT INTO world.entities (entity_type, entity_id, doc, parent_id, mod_origin, updated_at) VALUES ${tuples.join(', ')}`,
      params,
    )
  }
}

function snapshotPath(prefix: string): string {
  const dir = snapshotsDir()
  const ts = new Date().toISOString().replace(/[:.]/g, '-')
  return resolve(dir, `mud.snap.${prefix}.${ts}.sql`)
}

function assertMigrationsOk(results: RunResult['results'], target: string): void {
  const failed = results.find((r) => !r.ok)
  if (failed) {
    throw createError({
      statusCode: 500,
      statusMessage: `Migration v${failed.version} (${failed.name}) failed on ${target}: ${failed.error ?? 'unknown error'}`,
    })
  }
}

export async function runRelease(options: { note: string | null; releasedBy: string }): Promise<ReleaseRunResult> {
  if (!isReleaseConfigured()) {
    throw createError({ statusCode: 503, statusMessage: 'Releases are not configured: set MUD_DATABASE_URL_PROD' })
  }

  const betaPool = getPool()
  const rows = await fetchAllEntities(betaPool)
  if (rows.length === 0) {
    throw createError({ statusCode: 400, statusMessage: 'The beta world is empty; refusing to release an empty world' })
  }

  const backup = snapshotPath('pre-release')
  await runPgDumpTo(prodDatabaseUrl(), backup, ['world', '_meta'])

  const betaClient = await betaPool.connect()
  let betaMigrations: RunResult['results'] = []
  try {
    await ensureSchemasOn(betaClient)
    await ensureMigrationsTableOn(betaClient)
    betaMigrations = await runMigrationsOn(betaClient)
    assertMigrationsOk(betaMigrations, 'beta')
  } finally {
    betaClient.release()
  }

  const prodPool = getProdPool()
  const prodClient = await prodPool.connect()
  let released: ReleaseRecord | null = null
  let prodMigrations: RunResult['results'] = []
  try {
    await ensureSchemasOn(prodClient)
    await ensureMigrationsTableOn(prodClient)
    prodMigrations = await runMigrationsOn(prodClient)
    assertMigrationsOk(prodMigrations, 'prod')

    await prodClient.query('begin')
    try {
      await replaceEntities(prodClient, rows)
      const res = await prodClient.query<ReleaseRecord>(
        `INSERT INTO _meta._releases (version, note, released_by)
         VALUES ((SELECT COALESCE(MAX(version), 0) + 1 FROM _meta._releases), $1, $2)
         RETURNING version, note, released_by, released_at`,
        [options.note, options.releasedBy],
      )
      released = res.rows[0]!
      await prodClient.query('commit')
    } catch (e) {
      await prodClient.query('rollback').catch(() => {})
      throw e
    }
  } finally {
    prodClient.release()
  }

  try {
    await betaPool.query(
      `INSERT INTO _meta._releases (version, note, released_by, released_at)
       VALUES ($1, $2, $3, $4)
       ON CONFLICT (version) DO NOTHING`,
      [released.version, released.note, released.released_by, released.released_at],
    )
  } catch (e: unknown) {
    console.error('[release] could not mirror the release row into beta:', e)
  }

  return {
    version: released.version,
    note: released.note,
    releasedBy: released.released_by,
    releasedAt: released.released_at,
    entityCount: rows.length,
    backup,
    migrations: [...betaMigrations, ...prodMigrations],
  }
}

export async function syncFromProd(): Promise<SyncResult> {
  if (!isReleaseConfigured()) {
    throw createError({ statusCode: 503, statusMessage: 'Releases are not configured: set MUD_DATABASE_URL_PROD' })
  }

  const betaPool = getPool()
  const prodPool = getProdPool()
  const rows = await fetchAllEntities(prodPool)
  if (rows.length === 0) {
    throw createError({ statusCode: 400, statusMessage: 'The production world is empty; refusing to empty beta' })
  }

  const betaUrl = process.env.MUD_DATABASE_URL
  if (!betaUrl) throw createError({ statusCode: 503, statusMessage: 'MUD_DATABASE_URL is required' })
  const backup = snapshotPath('pre-sync')
  await runPgDumpTo(betaUrl, backup, ['world', '_meta'])

  const betaClient = await betaPool.connect()
  let migrations: RunResult['results'] = []
  try {
    await ensureSchemasOn(betaClient)
    await ensureMigrationsTableOn(betaClient)
    migrations = await runMigrationsOn(betaClient)
    assertMigrationsOk(migrations, 'beta')

    await betaClient.query('begin')
    try {
      await replaceEntities(betaClient, rows)
      const prodReleases = await prodPool.query<ReleaseRecord>(
        `SELECT version, note, released_by, released_at FROM _meta._releases ORDER BY version ASC`,
      )
      let copied = 0
      for (const r of prodReleases.rows) {
        const res = await betaClient.query(
          `INSERT INTO _meta._releases (version, note, released_by, released_at) VALUES ($1, $2, $3, $4) ON CONFLICT (version) DO NOTHING`,
          [r.version, r.note, r.released_by, r.released_at],
        )
        copied += res.rowCount ?? 0
      }
      await betaClient.query('commit')
      return { entityCount: rows.length, backup, releasesCopied: copied, migrations }
    } catch (e) {
      await betaClient.query('rollback').catch(() => {})
      throw e
    }
  } finally {
    betaClient.release()
  }
}
