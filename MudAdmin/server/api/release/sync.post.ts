import { syncFromProd } from '../../utils/release'

export default defineEventHandler(async () => {
  return syncFromProd()
})
