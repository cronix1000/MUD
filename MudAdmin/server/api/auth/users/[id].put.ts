import { createError, defineEventHandler, getRouterParam, readBody } from 'h3'
import { currentAdmin, findUserById, setUserAdmin, setUserEmail, setUserPassword, startAdminSession } from '../../../utils/adminAuth'
import { isValidEmail, isValidPassword } from '../../../utils/password'

export default defineEventHandler(async (event) => {
  const id = Number(getRouterParam(event, 'id'))
  if (!Number.isInteger(id) || id <= 0) {
    throw createError({ statusCode: 400, statusMessage: 'Unknown user.' })
  }
  if (!(await findUserById(id))) {
    throw createError({ statusCode: 404, statusMessage: 'That user no longer exists.' })
  }

  const body = await readBody<Record<string, unknown>>(event) ?? {}
  const wantsPassword = Object.hasOwn(body, 'password')
  const wantsEmail = Object.hasOwn(body, 'email')
  const wantsAdmin = Object.hasOwn(body, 'isAdmin')
  if (!wantsPassword && !wantsEmail && !wantsAdmin) {
    throw createError({ statusCode: 400, statusMessage: 'Nothing to change.' })
  }
  if (wantsPassword && !isValidPassword(body.password)) {
    throw createError({ statusCode: 400, statusMessage: 'Passwords need at least 8 characters.' })
  }
  const email = body.email
  if (wantsEmail && !(email === null || (typeof email === 'string' && isValidEmail(email.trim())))) {
    throw createError({ statusCode: 400, statusMessage: 'That email address does not look right.' })
  }
  const isAdmin = body.isAdmin === true
  const isSelf = (await currentAdmin(event))?.id === id
  if (wantsAdmin && !isAdmin && isSelf) {
    throw createError({ statusCode: 400, statusMessage: 'You cannot take the administrator flag away from the account you are signed in with.' })
  }

  if (wantsEmail) await setUserEmail(id, typeof email === 'string' ? email.trim() || null : null)
  if (wantsPassword) await setUserPassword(id, body.password as string)
  if (wantsAdmin) await setUserAdmin(id, isAdmin)

  if ((wantsPassword || wantsAdmin) && isSelf) {
    await startAdminSession(event, (await findUserById(id))!)
  }
  return { ok: true }
})
