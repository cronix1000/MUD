import { defineEventHandler } from 'h3'
import { countAdmins, currentAdmin, usersTableReady } from '../../utils/adminAuth'

export default defineEventHandler(async (event) => {
  const ready = await usersTableReady()
  const needsSetup = ready && (await countAdmins()) === 0
  return {
    user: await currentAdmin(event),
    needsSetup,
    setupBlocked: needsSetup && !process.env.MUD_ADMIN_TOKEN
      ? 'Creating the first administrator needs MUD_ADMIN_TOKEN. Set it for the admin server (docker/.env in production, MudAdmin/.env locally) and reload.'
      : '',
    tableMissing: !ready,
  }
})
