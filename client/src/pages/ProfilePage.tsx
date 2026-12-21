import { useAuth } from '../auth/AuthContext'
import { ProgressSection } from '../components/ProgressSection'

export function ProfilePage() {
  const { user } = useAuth()
  const isStudent = user?.roles.includes('Student') ?? false
  const name = user?.displayName ?? user?.userName ?? '?'
  const initial = name.charAt(0).toUpperCase()

  return (
    <div>
      <h1 className="text-xl font-bold">Trang cá nhân</h1>

      <div className="mt-6 flex items-center gap-4 rounded-xl border border-slate-200 bg-white p-5">
        <div className="flex h-14 w-14 shrink-0 items-center justify-center rounded-full bg-indigo-100 text-xl font-bold text-indigo-700">
          {initial}
        </div>
        <div className="min-w-0">
          <div className="truncate font-semibold">{name}</div>
          <div className="text-sm text-slate-500">@{user?.userName}</div>
          <div className="mt-1.5 flex flex-wrap gap-1.5">
            {user?.roles.map((role) => (
              <span
                key={role}
                className="rounded-full bg-slate-100 px-2 py-0.5 text-xs font-medium text-slate-600"
              >
                {role}
              </span>
            ))}
          </div>
        </div>
      </div>

      {isStudent ? (
        <div className="mt-8">
          <ProgressSection />
        </div>
      ) : (
        <p className="mt-6 text-sm text-slate-500">
          Phần “Tiến bộ” hiển thị cho tài khoản Học sinh.
        </p>
      )}
    </div>
  )
}
