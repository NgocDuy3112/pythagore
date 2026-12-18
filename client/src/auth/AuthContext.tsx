import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useState,
  type ReactNode,
} from 'react'
import { Navigate, useLocation } from 'react-router-dom'
import { api, setAccessToken, type AuthResponse, type MeResponse } from '../lib/api'

interface AuthContextValue {
  user: MeResponse | null
  loading: boolean
  login: (userName: string, password: string) => Promise<void>
  logout: () => Promise<void>
  completeExternalLogin: (code: string) => Promise<void>
}

const AuthContext = createContext<AuthContextValue | null>(null)

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<MeResponse | null>(null)
  const [loading, setLoading] = useState(true)

  useEffect(() => {
    let cancelled = false
    ;(async () => {
      try {
        const me = await api<MeResponse>('/api/auth/me')
        if (!cancelled) setUser(me)
      } catch {
        if (!cancelled) setUser(null)
      } finally {
        if (!cancelled) setLoading(false)
      }
    })()
    return () => {
      cancelled = true
    }
  }, [])

  const login = useCallback(async (userName: string, password: string) => {
    const session = await api<AuthResponse>('/api/auth/login', {
      method: 'POST',
      body: JSON.stringify({ userName, password }),
    })
    setAccessToken(session.accessToken)
    setUser(await api<MeResponse>('/api/auth/me'))
  }, [])

  const logout = useCallback(async () => {
    try {
      await api('/api/auth/logout', { method: 'POST' })
    } finally {
      setAccessToken(null)
      setUser(null)
    }
  }, [])

  const completeExternalLogin = useCallback(async (code: string) => {
    const session = await api<AuthResponse>('/api/auth/external/exchange', {
      method: 'POST',
      body: JSON.stringify({ code }),
    })
    setAccessToken(session.accessToken)
    setUser(await api<MeResponse>('/api/auth/me'))
  }, [])

  return (
    <AuthContext.Provider value={{ user, loading, login, logout, completeExternalLogin }}>
      {children}
    </AuthContext.Provider>
  )
}

export function useAuth(): AuthContextValue {
  const ctx = useContext(AuthContext)
  if (!ctx) throw new Error('useAuth must be used inside AuthProvider')
  return ctx
}

export function ProtectedRoute({ roles, children }: { roles?: string[]; children: ReactNode }) {
  const { user, loading } = useAuth()
  const location = useLocation()

  if (loading) {
    return (
      <div className="flex min-h-screen items-center justify-center text-slate-500">
        Đang tải…
      </div>
    )
  }
  if (!user) {
    return <Navigate to="/login" state={{ from: location }} replace />
  }
  if (roles && !roles.some((role) => user.roles.includes(role))) {
    return <Navigate to="/" replace />
  }
  return <>{children}</>
}
