import { useEffect, useState } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router-dom'
import { useAuth } from '../auth/AuthContext'
import { ApiError } from '../lib/api'

export function AuthCallbackPage() {
  const { completeExternalLogin } = useAuth()
  const navigate = useNavigate()
  const [params] = useSearchParams()
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    const providerError = params.get('error')
    if (providerError) {
      setError(decodeURIComponent(providerError))
      return
    }

    const code = params.get('code')
    if (!code) {
      setError('Thiếu mã đăng nhập')
      return
    }

    completeExternalLogin(code)
      .then(() => navigate('/', { replace: true }))
      .catch((err) => {
        if (err instanceof ApiError && err.serverMessage) setError(err.serverMessage)
        else setError('Đăng nhập thất bại, thử lại')
      })
  }, [params, completeExternalLogin, navigate])

  return (
    <div className="flex min-h-screen flex-col items-center justify-center bg-slate-50 px-4">
      {error ? (
        <div className="w-full max-w-sm rounded-xl border border-red-200 bg-white p-6 text-center shadow-sm">
          <div className="text-lg font-semibold text-red-600">Đăng nhập thất bại</div>
          <p className="mt-2 text-sm text-slate-600">{error}</p>
          <Link
            to="/login"
            className="mt-4 inline-block rounded-md bg-indigo-600 px-4 py-2 text-sm font-semibold text-white hover:bg-indigo-500"
          >
            Quay lại đăng nhập
          </Link>
        </div>
      ) : (
        <div className="text-sm text-slate-500">Đang đăng nhập…</div>
      )}
    </div>
  )
}
