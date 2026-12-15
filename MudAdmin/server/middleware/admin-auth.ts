import { createError, defineEventHandler, getRequestHeader, getRequestHost, sendRedirect } from 'h3'
import { currentAdmin } from '../utils/adminAuth'

const PUBLIC_API = new Set(['/api/auth/login', '/api/auth/logout', '/api/auth/me', '/api/auth/setup'])
const SAFE_METHODS = new Set(['GET', 'HEAD', 'OPTIONS'])

export default defineEventHandler(async (event) => {
  const path = (event.path ?? '').split('?')[0] ?? ''
  const isApi = path.startsWith('/api/')

  if (isApi) {
    if (PUBLIC_API.has(path)) return
  } else {
    const wantsPage = event.method === 'GET'
      && (getRequestHeader(event, 'accept') ?? '').includes('text/html')
    if (!wantsPage || path === '/login' || path.startsWith('/_')) return
  }

  const admin = await currentAdmin(event)
  if (!admin) {
    if (isApi) throw createError({ statusCode: 401, statusMessage: 'Not signed in' })
    return sendRedirect(event, `/login?redirect=${encodeURIComponent(path)}`, 302)
  }

  if (!SAFE_METHODS.has(event.method ?? 'GET')) {
    const origin = getRequestHeader(event, 'origin')
    if (origin) {
      let sameHost = false
      try {
        sameHost = new URL(origin).host === getRequestHost(event)
      } catch {
        sameHost = false
      }
      if (!sameHost) throw createError({ statusCode: 403, statusMessage: 'Requests from other sites are refused' })
    }
  }
})
