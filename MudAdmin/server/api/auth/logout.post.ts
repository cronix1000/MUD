import { defineEventHandler } from 'h3'
import { endAdminSession } from '../../utils/adminAuth'

export default defineEventHandler(async (event) => {
  await endAdminSession(event)
  return { ok: true }
})
