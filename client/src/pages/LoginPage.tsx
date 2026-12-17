import { useState, type FormEvent } from 'react'
import { Navigate, useLocation, useNavigate } from 'react-router-dom'
import { useAuth } from '../auth/AuthContext'
import { ApiError } from '../lib/api'

const DEMO_ACCOUNTS = [
  { userName: 'admin', password: 'Admin@123', role: 'Admin' },
  { userName: 'teacher', password: 'Teacher@123', role: 'Giáo viên' },
  { userName: 'student', password: 'Student@123', role: 'Học sinh' },
]

export function LoginPage() {
  const { user, login } = useAuth()
  const navigate = useNavigate()
  const location = useLocation()
  const [userName, setUserName] = useState('')
  const [password, setPassword] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [submitting, setSubmitting] = useState(false)

  if (user) return <Navigate to="/" replace />

  const from = (location.state as { from?: { pathname: string } } | null)?.from?.pathname ?? '/'

  const handleSubmit = async (event: FormEvent) => {
    event.preventDefault()
    setError(null)
    setSubmitting(true)
    try {
      await login(userName.trim(), password)
      navigate(from, { replace: true })
    } catch (err) {
      if (err instanceof ApiError && err.status === 423) {
        setError(err.serverMessage ?? 'Tài khoản đã bị khoá')
      } else if (err instanceof ApiError && err.status === 401) {
        setError('Sai tên đăng nhập hoặc mật khẩu')
      } else {
        setError('Không kết nối được máy chủ')
      }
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

        <form onSubmit={handleSubmit} className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm">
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
        </form>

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
      </div>
    </div>
  )
}
