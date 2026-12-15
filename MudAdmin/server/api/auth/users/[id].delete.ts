import { createError, defineEventHandler, getRouterParam } from 'h3'
import { countAdmins, currentAdmin, deleteUser, findUserById } from '../../../utils/adminAuth'

export default defineEventHandler(async (event) => {
  const id = Number(getRouterParam(event, 'id'))
  if (!Number.isInteger(id) || id <= 0) {
    throw createError({ statusCode: 400, statusMessage: 'Unknown user.' })
  }
  if ((await currentAdmin(event))?.id === id) {
    throw createError({ statusCode: 400, statusMessage: 'You cannot delete the account you are signed in with.' })
  }
  const row = await findUserById(id)
  if (!row) {
    throw createError({ statusCode: 404, statusMessage: 'That user no longer exists.' })
  }
  if (row.is_admin === true && (await countAdmins()) <= 1) {
    throw createError({ statusCode: 400, statusMessage: 'The last administrator cannot be deleted.' })
  }
  await deleteUser(id)
  return { ok: true }
})
