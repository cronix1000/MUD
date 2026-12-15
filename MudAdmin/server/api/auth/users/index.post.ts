import { createError, defineEventHandler, readBody } from 'h3'
import { createUser } from '../../../utils/adminAuth'
import { isValidEmail, isValidPassword, isValidUsername } from '../../../utils/password'

export default defineEventHandler(async (event) => {
  const body = await readBody<{ username?: unknown; password?: unknown; email?: unknown; isAdmin?: unknown }>(event)
  const email = typeof body?.email === 'string' ? body.email.trim() : ''
  if (!isValidUsername(body?.username)) {
    throw createError({ statusCode: 400, statusMessage: 'User names are 3 to 32 letters, digits, dots, dashes or underscores.' })
  }
  if (!isValidPassword(body?.password)) {
    throw createError({ statusCode: 400, statusMessage: 'Passwords need at least 8 characters.' })
  }
  if (!isValidEmail(email)) {
    throw createError({ statusCode: 400, statusMessage: 'That email address does not look right.' })
  }
  const row = await createUser({
    username: body!.username.trim(),
    password: body!.password,
    email: email || null,
    isAdmin: body?.isAdmin === true,
  })
  return { user: { id: Number(row.id), username: row.username, email: row.email ?? null, is_admin: row.is_admin === true } }
})
