import { releaseStatus } from '../../utils/release'

export default defineEventHandler(async () => {
  return releaseStatus()
})
