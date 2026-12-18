import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Fragment, useState, type FormEvent } from 'react'
import { api, ApiError } from '../lib/api'

interface UserItem {
  id: string
  userName: string
  displayName: string | null
  email: string | null
  roles: string[]
  lockedOut: boolean
}

interface UserList {
  total: number
  page: number
  size: number
  items: UserItem[]
}

const ALL_ROLES = ['Admin', 'Teacher', 'Student']

const ROLE_BADGE: Record<string, string> = {
  Admin: 'bg-purple-100 text-purple-700',
  Teacher: 'bg-sky-100 text-sky-700',
  Student: 'bg-emerald-100 text-emerald-700',
}

function readError(err: unknown): string {
  if (err instanceof ApiError) return err.serverMessage ?? `Lỗi ${err.status}`
  return 'Không kết nối được máy chủ'
}

function RoleBadges({ roles }: { roles: string[] }) {
  return (
    <div className="flex flex-wrap gap-1">
      {roles.map((role) => (
        <span key={role} className={`rounded-full px-2 py-0.5 text-xs font-medium ${ROLE_BADGE[role] ?? 'bg-slate-100 text-slate-600'}`}>
          {role}
        </span>
      ))}
    </div>
  )
}

interface CreateForm {
  userName: string
  password: string
  email: string
  displayName: string
  roles: string[]
}

const EMPTY_FORM: CreateForm = { userName: '', password: '', email: '', displayName: '', roles: ['Student'] }

export function AdminUsersPage() {
  const queryClient = useQueryClient()
  const [searchInput, setSearchInput] = useState('')
  const [search, setSearch] = useState('')
  const [showCreate, setShowCreate] = useState(false)
  const [form, setForm] = useState<CreateForm>(EMPTY_FORM)
  const [formError, setFormError] = useState<string | null>(null)
  const [editingId, setEditingId] = useState<string | null>(null)
  const [editForm, setEditForm] = useState<{ email: string; displayName: string; roles: string[] }>({ email: '', displayName: '', roles: [] })
  const [pwdId, setPwdId] = useState<string | null>(null)
  const [newPassword, setNewPassword] = useState('')
  const [rowError, setRowError] = useState<string | null>(null)

  const usersQuery = useQuery({
    queryKey: ['users', search],
    queryFn: () => api<UserList>(`/api/users?q=${encodeURIComponent(search)}&size=100`),
  })

  const invalidate = () => queryClient.invalidateQueries({ queryKey: ['users'] })

  const handleMutationError = (err: unknown) => setRowError(readError(err))

  const createMutation = useMutation({
    mutationFn: (body: CreateForm) =>
      api('/api/users', { method: 'POST', body: JSON.stringify(body) }),
    onSuccess: () => {
      void invalidate()
      setForm(EMPTY_FORM)
      setFormError(null)
      setShowCreate(false)
    },
    onError: (err) => setFormError(readError(err)),
  })

  const updateMutation = useMutation({
    mutationFn: ({ id, body }: { id: string; body: unknown }) =>
      api(`/api/users/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
    onSuccess: () => {
      void invalidate()
      setEditingId(null)
      setRowError(null)
    },
    onError: handleMutationError,
  })

  const passwordMutation = useMutation({
    mutationFn: ({ id, password }: { id: string; password: string }) =>
      api(`/api/users/${id}/password`, { method: 'POST', body: JSON.stringify({ password }) }),
    onSuccess: () => {
      setPwdId(null)
      setNewPassword('')
      setRowError(null)
    },
    onError: handleMutationError,
  })

  const lockMutation = useMutation({
    mutationFn: ({ id, locked }: { id: string; locked: boolean }) =>
      api(`/api/users/${id}/lock`, { method: 'POST', body: JSON.stringify({ locked }) }),
    onSuccess: () => {
      void invalidate()
      setRowError(null)
    },
    onError: handleMutationError,
  })

  const submitSearch = (e: FormEvent) => {
    e.preventDefault()
    setSearch(searchInput.trim())
  }

  const submitCreate = (e: FormEvent) => {
    e.preventDefault()
    createMutation.mutate(form)
  }

  const startEdit = (user: UserItem) => {
    setPwdId(null)
    setRowError(null)
    setEditingId(user.id)
    setEditForm({ email: user.email ?? '', displayName: user.displayName ?? '', roles: [...user.roles] })
  }

  const toggleRole = (roles: string[], role: string, set: (r: string[]) => void) =>
    set(roles.includes(role) ? roles.filter((r) => r !== role) : [...roles, role])

  return (
    <div>
      <div className="mb-5 flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-xl font-bold">Quản lý tài khoản</h1>
          <p className="mt-1 text-sm text-slate-500">{usersQuery.data?.total ?? 0} tài khoản</p>
        </div>
        <button
          onClick={() => { setShowCreate(!showCreate); setFormError(null) }}
          className="rounded-md bg-indigo-600 px-4 py-2 text-sm font-semibold text-white hover:bg-indigo-500"
        >
          {showCreate ? 'Đóng' : '+ Tạo tài khoản'}
        </button>
      </div>

      <form onSubmit={submitSearch} className="mb-4 flex gap-2">
        <input
          value={searchInput}
          onChange={(e) => setSearchInput(e.target.value)}
          placeholder="Tìm theo tên / email…"
          className="w-72 rounded-md border border-slate-300 px-3 py-2 text-sm focus:border-indigo-500 focus:outline-none"
        />
        <button type="submit" className="rounded-md border border-slate-300 px-4 py-2 text-sm hover:bg-slate-100">Tìm</button>
      </form>

      {showCreate && (
        <form onSubmit={submitCreate} className="mb-6 rounded-xl border border-indigo-200 bg-indigo-50/50 p-4">
          <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
            <label className="text-sm">
              Tên đăng nhập *
              <input required minLength={3} value={form.userName} onChange={(e) => setForm({ ...form, userName: e.target.value })}
                className="mt-1 w-full rounded-md border border-slate-300 px-3 py-2 text-sm" />
            </label>
            <label className="text-sm">
              Mật khẩu *
              <input required type="password" value={form.password} onChange={(e) => setForm({ ...form, password: e.target.value })}
                className="mt-1 w-full rounded-md border border-slate-300 px-3 py-2 text-sm" />
            </label>
            <label className="text-sm">
              Email
              <input type="email" value={form.email} onChange={(e) => setForm({ ...form, email: e.target.value })}
                className="mt-1 w-full rounded-md border border-slate-300 px-3 py-2 text-sm" />
            </label>
            <label className="text-sm">
              Tên hiển thị
              <input value={form.displayName} onChange={(e) => setForm({ ...form, displayName: e.target.value })}
                className="mt-1 w-full rounded-md border border-slate-300 px-3 py-2 text-sm" />
            </label>
            <div className="text-sm">
              Role *
              <div className="mt-2 flex gap-4">
                {ALL_ROLES.map((role) => (
                  <label key={role} className="flex items-center gap-1.5">
                    <input type="checkbox" checked={form.roles.includes(role)}
                      onChange={() => toggleRole(form.roles, role, (roles) => setForm({ ...form, roles }))} />
                    {role}
                  </label>
                ))}
              </div>
            </div>
          </div>
          {formError && <p className="mt-3 text-sm text-red-600">{formError}</p>}
          <button type="submit" disabled={createMutation.isPending}
            className="mt-4 rounded-md bg-indigo-600 px-4 py-2 text-sm font-semibold text-white hover:bg-indigo-500 disabled:opacity-50">
            {createMutation.isPending ? 'Đang tạo…' : 'Tạo tài khoản'}
          </button>
        </form>
      )}

      {rowError && (
        <div className="mb-4 rounded-md border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-700">
          {rowError}{' '}
          <button className="underline" onClick={() => setRowError(null)}>đóng</button>
        </div>
      )}

      <div className="overflow-x-auto rounded-xl border border-slate-200 bg-white">
        <table className="w-full text-sm">
          <thead className="border-b border-slate-200 bg-slate-50 text-left text-xs font-semibold uppercase text-slate-500">
            <tr>
              <th className="px-4 py-3">Tài khoản</th>
              <th className="px-4 py-3">Email</th>
              <th className="px-4 py-3">Role</th>
              <th className="px-4 py-3">Trạng thái</th>
              <th className="px-4 py-3 text-right">Thao tác</th>
            </tr>
          </thead>
          <tbody>
            {usersQuery.isLoading && (
              <tr><td colSpan={5} className="px-4 py-6 text-center text-slate-400">Đang tải…</td></tr>
            )}
            {usersQuery.data?.items.map((user) => (
              <Fragment key={user.id}>
                <tr key={user.id} className="border-b border-slate-100 last:border-0">
                  <td className="px-4 py-3">
                    <div className="font-medium">{user.userName}</div>
                    <div className="text-xs text-slate-500">{user.displayName}</div>
                  </td>
                  <td className="px-4 py-3 text-slate-600">{user.email ?? '—'}</td>
                  <td className="px-4 py-3"><RoleBadges roles={user.roles} /></td>
                  <td className="px-4 py-3">
                    {user.lockedOut
                      ? <span className="text-xs font-medium text-red-600">Đã khoá</span>
                      : <span className="text-xs font-medium text-emerald-600">Hoạt động</span>}
                  </td>
                  <td className="px-4 py-3 text-right whitespace-nowrap">
                    <button onClick={() => startEdit(user)} className="mr-3 text-indigo-600 hover:underline">Sửa</button>
                    <button onClick={() => { setEditingId(null); setPwdId(pwdId === user.id ? null : user.id); setNewPassword(''); setRowError(null) }}
                      className="mr-3 text-slate-600 hover:underline">Mật khẩu</button>
                    <button
                      onClick={() => lockMutation.mutate({ id: user.id, locked: !user.lockedOut })}
                      className={user.lockedOut ? 'text-emerald-600 hover:underline' : 'text-red-600 hover:underline'}>
                      {user.lockedOut ? 'Mở khoá' : 'Khoá'}
                    </button>
                  </td>
                </tr>
                {editingId === user.id && (
                  <tr key={`${user.id}-edit`} className="border-b border-slate-100 bg-indigo-50/40">
                    <td colSpan={5} className="px-4 py-3">
                      <div className="flex flex-wrap items-end gap-3">
                        <label className="text-xs">Email
                          <input value={editForm.email} onChange={(e) => setEditForm({ ...editForm, email: e.target.value })}
                            className="ml-2 rounded-md border border-slate-300 px-2 py-1.5 text-sm" />
                        </label>
                        <label className="text-xs">Tên hiển thị
                          <input value={editForm.displayName} onChange={(e) => setEditForm({ ...editForm, displayName: e.target.value })}
                            className="ml-2 rounded-md border border-slate-300 px-2 py-1.5 text-sm" />
                        </label>
                        <div className="flex gap-3 text-xs">
                          {ALL_ROLES.map((role) => (
                            <label key={role} className="flex items-center gap-1">
                              <input type="checkbox" checked={editForm.roles.includes(role)}
                                onChange={() => toggleRole(editForm.roles, role, (roles) => setEditForm({ ...editForm, roles }))} />
                              {role}
                            </label>
                          ))}
                        </div>
                        <button onClick={() => updateMutation.mutate({ id: user.id, body: editForm })}
                          disabled={updateMutation.isPending}
                          className="rounded-md bg-indigo-600 px-3 py-1.5 text-xs font-semibold text-white disabled:opacity-50">Lưu</button>
                        <button onClick={() => setEditingId(null)} className="text-xs text-slate-500 hover:underline">Huỷ</button>
                      </div>
                    </td>
                  </tr>
                )}
                {pwdId === user.id && (
                  <tr key={`${user.id}-pwd`} className="border-b border-slate-100 bg-amber-50/50">
                    <td colSpan={5} className="px-4 py-3">
                      <div className="flex items-center gap-3">
                        <span className="text-xs font-medium">Mật khẩu mới cho {user.userName}:</span>
                        <input type="password" value={newPassword} onChange={(e) => setNewPassword(e.target.value)}
                          className="rounded-md border border-slate-300 px-2 py-1.5 text-sm" />
                        <button onClick={() => passwordMutation.mutate({ id: user.id, password: newPassword })}
                          disabled={passwordMutation.isPending || newPassword.length < 6}
                          className="rounded-md bg-amber-600 px-3 py-1.5 text-xs font-semibold text-white disabled:opacity-50">Đặt lại</button>
                        <button onClick={() => setPwdId(null)} className="text-xs text-slate-500 hover:underline">Huỷ</button>
                      </div>
                    </td>
                  </tr>
                )}
              </Fragment>
            ))}
            {usersQuery.data?.items.length === 0 && !usersQuery.isLoading && (
              <tr><td colSpan={5} className="px-4 py-6 text-center text-slate-400">Không có tài khoản nào</td></tr>
            )}
          </tbody>
        </table>
      </div>
    </div>
  )
}
