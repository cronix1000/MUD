import { randomBytes } from 'node:crypto'
import { createError, defineEventHandler, readBody } from 'h3'
import {
  clearLoginFailures,
  findUserByUsername,
  loginWaitSeconds,
  recordLoginFailure,
  startAdminSession,
  touchUserLogin,
  usersTableReady,
} from '../../utils/adminAuth'
import { hashPassword, verifyPassword } from '../../utils/password'

let dummyHash: Promise<string> | null = null

function dummyVerify(password: string): Promise<boolean> {
  dummyHash ??= hashPassword(randomBytes(16).toString('hex'))
  return dummyHash.then((hash) => verifyPassword(password, hash))
}

export default defineEventHandler(async (event) => {
  const body = await readBody<{ username?: unknown; password?: unknown }>(event)
  const username = typeof body?.username === 'string' ? body.username.trim() : ''
  const password = typeof body?.password === 'string' ? body.password : ''

  const wait = loginWaitSeconds(event, username || '-')
  if (wait > 0) {
    throw createError({ statusCode: 429, statusMessage: `Too many wrong attempts. Try again in ${Math.max(1, Math.ceil(wait / 60))} minute(s).` })
  }
  if (!username || !password) {
    throw createError({ statusCode: 400, statusMessage: 'Enter a user name and password.' })
  }
  if (!(await usersTableReady())) {
    throw createError({ statusCode: 503, statusMessage: 'Administrator accounts are not set up yet. Run the database migrations (npm run db:migrate) first.' })
  }

  const row = await findUserByUsername(username)
  const ok = row ? await verifyPassword(password, row.password_hash) : await dummyVerify(password)
  if (!row || !ok || row.is_admin !== true) {
    recordLoginFailure(event, username)
    throw createError({ statusCode: 401, statusMessage: 'Wrong user name or password.' })
  }

  clearLoginFailures(event, username)
  await touchUserLogin(Number(row.id))
  const user = await startAdminSession(event, row)
  return { user }
})
