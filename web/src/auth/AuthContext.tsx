import { createContext, useContext, useEffect, useState, type ReactNode } from 'react'
import { api, ensureXsrf } from '../api/client'
import type { UserInfo } from '../api/types'

type AuthState = {
  user: UserInfo | null
  loading: boolean
  login: (username: string, password: string) => Promise<void>
  logout: () => Promise<void>
  refresh: () => Promise<void>
}

const Ctx = createContext<AuthState | null>(null)

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<UserInfo | null>(null)
  const [loading, setLoading] = useState(true)

  const refresh = async () => {
    try {
      const res = await api.get<UserInfo>('/api/v1/auth/me')
      setUser(res.data)
      await ensureXsrf()
    } catch {
      setUser(null)
    } finally {
      setLoading(false)
    }
  }

  useEffect(() => { refresh() }, [])

  const login = async (username: string, password: string) => {
    const res = await api.post<UserInfo>('/api/v1/auth/login', { username, password })
    setUser(res.data)
    await ensureXsrf()
  }

  const logout = async () => {
    try { await api.post('/api/v1/auth/logout') } catch {}
    setUser(null)
  }

  return <Ctx.Provider value={{ user, loading, login, logout, refresh }}>{children}</Ctx.Provider>
}

export function useAuth() {
  const v = useContext(Ctx)
  if (!v) throw new Error('AuthProvider missing')
  return v
}
