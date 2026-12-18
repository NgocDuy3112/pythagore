import { useEffect, useState, type FormEvent } from 'react'
import { Navigate, useLocation, useNavigate } from 'react-router-dom'
import { useAuth } from '../auth/AuthContext'
import { api, ApiError } from '../lib/api'

const DEMO_ACCOUNTS = [
  { userName: 'admin', password: 'Admin@123', role: 'Admin' },
  { userName: 'teacher', password: 'Teacher@123', role: 'Giáo viên' },
  { userName: 'student', password: 'Student@123', role: 'Học sinh' },
]

function readError(err: unknown, fallback: string): string {
  if (err instanceof ApiError && err.status === 401) return 'Sai tên đăng nhập hoặc mật khẩu'
  if (err instanceof ApiError && err.status === 423) return err.serverMessage ?? 'Tài khoản đã bị khoá'
  if (err instanceof ApiError && err.serverMessage) return err.serverMessage
  return fallback
}

export function LoginPage() {
  const { user, login } = useAuth()
  const navigate = useNavigate()
  const location = useLocation()
  const [mode, setMode] = useState<'login' | 'register'>('login')
  const [userName, setUserName] = useState('')
  const [password, setPassword] = useState('')
  const [email, setEmail] = useState('')
  const [displayName, setDisplayName] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [submitting, setSubmitting] = useState(false)
  const [providers, setProviders] = useState({ google: false, microsoft: false })

  useEffect(() => {
    api<{ google: boolean; microsoft: boolean }>('/api/auth/external-providers')
      .then(setProviders)
      .catch(() => setProviders({ google: false, microsoft: false }))
  }, [])

  if (user) return <Navigate to="/" replace />

  const from = (location.state as { from?: { pathname: string } } | null)?.from?.pathname ?? '/'

  const handleLogin = async (event: FormEvent) => {
    event.preventDefault()
    setError(null)
    setSubmitting(true)
    try {
      await login(userName.trim(), password)
      navigate(from, { replace: true })
    } catch (err) {
      setError(readError(err, 'Không kết nối được máy chủ'))
    } finally {
      setSubmitting(false)
    }
  }

  const handleRegister = async (event: FormEvent) => {
    event.preventDefault()
    setError(null)
    setSubmitting(true)
    try {
      await api('/api/auth/register', {
        method: 'POST',
        body: JSON.stringify({ email: email.trim(), password, displayName: displayName.trim() }),
      })
      await login(email.trim(), password)
      navigate('/', { replace: true })
    } catch (err) {
      setError(readError(err, 'Không kết nối được máy chủ'))
    } finally {
      setSubmitting(false)
    }
  }

  return (
    <div className="flex min-h-screen items-center justify-center bg-slate-50 px-4">
      <div className="w-full max-w-sm">
        <div className="mb-6 text-center">
          <div className="text-2xl font-bold text-indigo-600">◆ Pythagore</div>
          <div className="mt-1 text-sm text-slate-500">Nền tảng thi & ôn tập Toán</div>
        </div>

        <div className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm">
          <div className="mb-4 flex rounded-lg bg-slate-100 p-1 text-sm font-medium">
            <button
              onClick={() => { setMode('login'); setError(null) }}
              className={`flex-1 rounded-md py-1.5 ${mode === 'login' ? 'bg-white text-slate-900 shadow' : 'text-slate-500'}`}
            >
              Đăng nhập
            </button>
            <button
              onClick={() => { setMode('register'); setError(null) }}
              className={`flex-1 rounded-md py-1.5 ${mode === 'register' ? 'bg-white text-slate-900 shadow' : 'text-slate-500'}`}
            >
              Đăng ký
            </button>
          </div>

          {mode === 'login' ? (
            <form onSubmit={handleLogin}>
              <label className="block text-sm font-medium text-slate-700">
                Tên đăng nhập
                <input
                  value={userName}
                  onChange={(e) => setUserName(e.target.value)}
                  autoComplete="username"
                  autoFocus
                  required
                  className="mt-1 w-full rounded-md border border-slate-300 px-3 py-2 text-sm focus:border-indigo-500 focus:outline-none focus:ring-1 focus:ring-indigo-500"
                />
              </label>
              <label className="mt-4 block text-sm font-medium text-slate-700">
                Mật khẩu
                <input
                  type="password"
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  autoComplete="current-password"
                  required
                  className="mt-1 w-full rounded-md border border-slate-300 px-3 py-2 text-sm focus:border-indigo-500 focus:outline-none focus:ring-1 focus:ring-indigo-500"
                />
              </label>

              {error && <p className="mt-3 text-sm text-red-600">{error}</p>}

              <button
                type="submit"
                disabled={submitting}
                className="mt-5 w-full rounded-md bg-indigo-600 px-4 py-2 text-sm font-semibold text-white hover:bg-indigo-500 disabled:opacity-50"
              >
                {submitting ? 'Đang đăng nhập…' : 'Đăng nhập'}
              </button>

              {(providers.google || providers.microsoft) && (
                <>
                  <div className="my-3 flex items-center gap-2 text-xs text-slate-400">
                    <div className="h-px flex-1 bg-slate-200" />
                    hoặc
                    <div className="h-px flex-1 bg-slate-200" />
                  </div>
                  <div className="flex gap-2">
                    {providers.google && (
                      <button
                        type="button"
                        onClick={() => { window.location.href = '/api/auth/external/google' }}
                        className="flex-1 rounded-md border border-slate-300 px-3 py-2 text-sm font-medium hover:bg-slate-50"
                      >
                        Google
                      </button>
                    )}
                    {providers.microsoft && (
                      <button
                        type="button"
                        onClick={() => { window.location.href = '/api/auth/external/microsoft' }}
                        className="flex-1 rounded-md border border-slate-300 px-3 py-2 text-sm font-medium hover:bg-slate-50"
                      >
                        Microsoft
                      </button>
                    )}
                  </div>
                </>
              )}
            </form>
          ) : (
            <form onSubmit={handleRegister}>
              <label className="block text-sm font-medium text-slate-700">
                Email
                <input
                  type="email"
                  value={email}
                  onChange={(e) => setEmail(e.target.value)}
                  autoComplete="email"
                  autoFocus
                  required
                  className="mt-1 w-full rounded-md border border-slate-300 px-3 py-2 text-sm focus:border-indigo-500 focus:outline-none focus:ring-1 focus:ring-indigo-500"
                />
              </label>
              <label className="mt-4 block text-sm font-medium text-slate-700">
                Tên hiển thị
                <input
                  value={displayName}
                  onChange={(e) => setDisplayName(e.target.value)}
                  className="mt-1 w-full rounded-md border border-slate-300 px-3 py-2 text-sm focus:border-indigo-500 focus:outline-none focus:ring-1 focus:ring-indigo-500"
                />
              </label>
              <label className="mt-4 block text-sm font-medium text-slate-700">
                Mật khẩu
                <input
                  type="password"
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  autoComplete="new-password"
                  required
                  minLength={6}
                  className="mt-1 w-full rounded-md border border-slate-300 px-3 py-2 text-sm focus:border-indigo-500 focus:outline-none focus:ring-1 focus:ring-indigo-500"
                />
              </label>

              {error && <p className="mt-3 text-sm text-red-600">{error}</p>}

              <button
                type="submit"
                disabled={submitting}
                className="mt-5 w-full rounded-md bg-indigo-600 px-4 py-2 text-sm font-semibold text-white hover:bg-indigo-500 disabled:opacity-50"
              >
                {submitting ? 'Đang đăng ký…' : 'Đăng ký tài khoản Học sinh'}
              </button>
              <p className="mt-3 text-xs text-slate-500">
                Tài khoản Học sinh tự đăng ký · Giáo viên/Admin do quản trị viên tạo
              </p>
            </form>
          )}
        </div>

        {mode === 'login' && (
          <div className="mt-4 rounded-lg border border-dashed border-slate-300 p-3 text-xs text-slate-500">
            <div className="mb-1 font-semibold text-slate-600">Tài khoản demo (Phase 0):</div>
            {DEMO_ACCOUNTS.map((a) => (
              <button
                key={a.userName}
                type="button"
                onClick={() => {
                  setUserName(a.userName)
                  setPassword(a.password)
                }}
                className="mr-3 underline hover:text-indigo-600"
              >
                {a.userName} ({a.role})
              </button>
            ))}
          </div>
        )}
      </div>
    </div>
  )
}
