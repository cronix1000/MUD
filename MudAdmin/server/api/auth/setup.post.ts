import { createError, defineEventHandler, readBody } from 'h3'
import { countAdmins, createUser, loginWaitSeconds, recordLoginFailure, startAdminSession, touchUserLogin, usersTableReady } from '../../utils/adminAuth'
import { isValidEmail, isValidPassword, isValidUsername, secretsMatch } from '../../utils/password'

export default defineEventHandler(async (event) => {
  const wait = loginWaitSeconds(event, 'setup')
  if (wait > 0) {
    throw createError({ statusCode: 429, statusMessage: `Too many wrong attempts. Try again in ${Math.max(1, Math.ceil(wait / 60))} minute(s).` })
  }
  if (!(await usersTableReady())) {
    throw createError({ statusCode: 503, statusMessage: 'Administrator accounts are not set up yet. Run the database migrations (npm run db:migrate) first.' })
  }
  if ((await countAdmins()) > 0) {
    throw createError({ statusCode: 403, statusMessage: 'An administrator already exists. Sign in instead.' })
  }
  const expected = process.env.MUD_ADMIN_TOKEN ?? ''
  if (!expected) {
    throw createError({ statusCode: 503, statusMessage: 'Creating the first administrator needs MUD_ADMIN_TOKEN. Set it for the admin server and reload.' })
  }

  const body = await readBody<{ token?: unknown; username?: unknown; password?: unknown; email?: unknown }>(event)
  const token = typeof body?.token === 'string' ? body.token.trim() : ''
  const email = typeof body?.email === 'string' ? body.email.trim() : ''
  if (!secretsMatch(token, expected)) {
    recordLoginFailure(event, 'setup')
    throw createError({ statusCode: 401, statusMessage: 'Wrong admin token.' })
  }
  if (!isValidUsername(body?.username)) {
    throw createError({ statusCode: 400, statusMessage: 'User names are 3 to 32 letters, digits, dots, dashes or underscores.' })
  }
  if (!isValidPassword(body?.password)) {
    throw createError({ statusCode: 400, statusMessage: 'Passwords need at least 8 characters.' })
  }
  if (!isValidEmail(email)) {
    throw createError({ statusCode: 400, statusMessage: 'That email address does not look right.' })
  }

  const row = await createUser({ username: body!.username.trim(), password: body!.password, email: email || null, isAdmin: true })
  await touchUserLogin(Number(row.id))
  const user = await startAdminSession(event, row)
  return { user }
})
