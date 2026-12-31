import axios from 'axios'
import { getActiveLocale } from '../i18n/locale'

export const api = axios.create({
  baseURL: '/',
  withCredentials: true,
  headers: { 'Content-Type': 'application/json' },
})

function getCookie(name: string): string | null {
  const match = document.cookie.match(new RegExp('(^| )' + name + '=([^;]+)'))
  return match ? decodeURIComponent(match[2]) : null
}

let xsrfReady = false

export async function ensureXsrf() {
  if (xsrfReady) return
  try {
    await api.get('/api/v1/auth/xsrf')
    xsrfReady = true
  } catch {
    // ignore (not logged in)
  }
}

api.interceptors.request.use(async (config) => {
  config.headers = config.headers || {}
  ;(config.headers as any)['Accept-Language'] = getActiveLocale()
  const method = (config.method || 'get').toLowerCase()
  if (!['get', 'head', 'options'].includes(method)) {
    if (!xsrfReady) {
      try { await api.get('/api/v1/auth/xsrf'); xsrfReady = true } catch {}
    }
    const token = getCookie('XSRF-TOKEN')
    if (token) {
      config.headers = config.headers || {}
      ;(config.headers as any)['X-XSRF-TOKEN'] = token
    }
  }
  return config
})

api.interceptors.response.use(
  (r) => r,
  async (error) => {
    const status = error?.response?.status
    if (status === 401) {
      xsrfReady = false
      if (!window.location.pathname.startsWith('/login')) {
        const ret = encodeURIComponent(window.location.pathname + window.location.search)
        window.location.href = `/login?returnUrl=${ret}`
      }
    }
    if (status === 403) {
      // antiforgery token might be stale - reset once
      xsrfReady = false
    }
    return Promise.reject(error)
  },
)
