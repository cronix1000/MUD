import { defineEventHandler } from 'h3'
import { listUsers } from '../../../utils/adminAuth'

export default defineEventHandler(async () => {
  return { users: await listUsers() }
})
