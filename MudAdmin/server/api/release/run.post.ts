import { requireAdmin } from '../../utils/adminAuth'
import { runRelease } from '../../utils/release'

export default defineEventHandler(async (event) => {
  const admin = await requireAdmin(event)
  const body = await readBody<{ note?: unknown }>(event).catch(() => ({}) as { note?: unknown })
  const note = typeof body?.note === 'string' && body.note.trim() ? body.note.trim().slice(0, 500) : null
  return runRelease({ note, releasedBy: admin.username })
})
