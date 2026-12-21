import { Link, NavLink, Outlet, useNavigate } from 'react-router-dom'
import { useAuth } from '../auth/AuthContext'

const NAV: { to: string; label: string; roles: string[] }[] = [
  { to: '/documents', label: 'Tài liệu', roles: ['Teacher', 'Admin', 'Student'] },
  { to: '/questions', label: 'Câu hỏi', roles: ['Teacher', 'Admin', 'Student'] },
  { to: '/exams', label: 'Phòng thi', roles: ['Teacher', 'Admin', 'Student'] },
  { to: '/profile', label: 'Trang cá nhân', roles: ['Teacher', 'Admin', 'Student'] },
  { to: '/teacher', label: 'Giáo viên', roles: ['Teacher', 'Admin'] },
  { to: '/student', label: 'Học sinh', roles: ['Student', 'Admin'] },
  { to: '/admin', label: 'Quản trị', roles: ['Admin'] },
]

export function Shell() {
  const { user, logout } = useAuth()
  const navigate = useNavigate()

  const handleLogout = async () => {
    await logout()
    navigate('/login', { replace: true })
  }

  const items = NAV.filter((item) => user?.roles.some((role) => item.roles.includes(role)))

  return (
    <div className="min-h-screen bg-slate-50 text-slate-900">
      <header className="border-b border-slate-200 bg-white">
        <div className="mx-auto flex h-14 max-w-6xl items-center justify-between px-4">
          <Link to="/" className="text-lg font-bold tracking-tight text-indigo-600">
            ◆ Pythagore
          </Link>
          <nav className="flex items-center gap-1">
            {items.map((item) => (
              <NavLink
                key={item.to}
                to={item.to}
                className={({ isActive }) =>
                  `rounded-md px-3 py-1.5 text-sm font-medium ${
                    isActive ? 'bg-indigo-50 text-indigo-700' : 'text-slate-600 hover:bg-slate-100'
                  }`
                }
              >
                {item.label}
              </NavLink>
            ))}
          </nav>
          <div className="flex items-center gap-3 text-sm">
            <span className="text-slate-500">
              {user?.displayName ?? user?.userName}
              <span className="ml-2 rounded-full bg-slate-100 px-2 py-0.5 text-xs font-medium text-slate-600">
                {user?.roles.join(', ')}
              </span>
            </span>
            <button
              onClick={handleLogout}
              className="rounded-md border border-slate-200 px-3 py-1.5 text-slate-600 hover:bg-slate-100"
            >
              Đăng xuất
            </button>
          </div>
        </div>
      </header>
      <main className="mx-auto max-w-6xl px-4 py-8">
        <Outlet />
      </main>
    </div>
  )
}
