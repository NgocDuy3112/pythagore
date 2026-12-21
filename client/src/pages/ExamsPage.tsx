import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { useAuth } from '../auth/AuthContext'
import { api, ApiError } from '../lib/api'

export interface ExamRoomDto {
  id: number
  code: string
  title: string
  opensAt: string
  closesAt: string
  durationMinutes: number
  shuffleQuestions: boolean
  shuffleOptions: boolean
  showResultPolicy: string
  questionCount: number
  attemptCount: number
  status: string
  createdAt: string
}

const STATUS_BADGE: Record<string, string> = {
  Upcoming: 'bg-amber-100 text-amber-700',
  Open: 'bg-emerald-100 text-emerald-700',
  Closed: 'bg-slate-100 text-slate-500',
}

const STATUS_LABEL: Record<string, string> = {
  Upcoming: 'Sắp mở',
  Open: 'Đang mở',
  Closed: 'Đã đóng',
}

const inputClass =
  'w-full rounded-md border border-slate-300 px-3 py-2 text-sm focus:border-indigo-500 focus:outline-none focus:ring-1 focus:ring-indigo-500'

function readError(err: unknown): string {
  if (err instanceof ApiError) return err.serverMessage ?? `Lỗi ${err.status}`
  return 'Không kết nối được máy chủ'
}

function formatRange(opensAt: string, closesAt: string): string {
  const fmt = (value: string) =>
    new Date(value).toLocaleString('vi-VN', {
      day: '2-digit',
      month: '2-digit',
      hour: '2-digit',
      minute: '2-digit',
    })
  return `${fmt(opensAt)} → ${fmt(closesAt)}`
}

interface MockSummary {
  attemptsUsedToday: number
  limit: number
  poolTotal: number
  singleChoice: number
  trueFalse: number
  numberInput: number
  enabled: boolean
}

const MOCK_QUOTA = [
  { type: 'Trắc nghiệm', quota: 12, count: (s: MockSummary) => s.singleChoice },
  { type: 'Đúng/Sai', quota: 4, count: (s: MockSummary) => s.trueFalse },
  { type: 'Trả lời ngắn', quota: 6, count: (s: MockSummary) => s.numberInput },
]

function MockCard() {
  const navigate = useNavigate()
  const [error, setError] = useState<string | null>(null)

  const summaryQuery = useQuery({
    queryKey: ['mock-summary'],
    queryFn: () => api<MockSummary>('/api/mock/summary'),
  })

  const startMutation = useMutation({
    mutationFn: () =>
      api<{ attemptId: number }>('/api/mock/attempts', { method: 'POST' }),
    onSuccess: (data) => navigate(`/exams/take/${data.attemptId}`),
    onError: (err) => setError(readError(err)),
  })

  const summary = summaryQuery.data
  const used = summary?.attemptsUsedToday ?? 0
  const limit = summary?.limit ?? 2
  const remaining = limit - used
  const setSize = summary
    ? MOCK_QUOTA.reduce((sum, part) => sum + Math.min(part.quota, part.count(summary)), 0)
    : 0
  const disabled = !summary || !summary.enabled || remaining <= 0

  return (
    <div className="mx-auto mb-8 max-w-md rounded-xl border border-indigo-200 bg-indigo-50/50 p-6">
      <div className="flex items-start justify-between gap-3">
        <div>
          <h2 className="font-semibold">Thi thử tốt nghiệp THPT2025</h2>
          <p className="mt-1 text-sm text-slate-600">
           22 câu ·90 phút ·12+4+6 · thang điểm10
          </p>
        </div>
        <span className="rounded-full bg-indigo-100 px-2.5 py-1 text-xs font-medium text-indigo-700">
          {used}/{limit} lần hôm nay
        </span>
      </div>

      {summary && summary.enabled && setSize < 22 && (
        <p className="mt-3 rounded-md bg-amber-50 px-3 py-2 text-xs text-amber-700">
          Ngân hàng chưa đủ dạng — bộ hôm nay lấy được {setSize} câu.
        </p>
      )}
      {summary && !summary.enabled && (
        <p className="mt-3 rounded-md bg-slate-100 px-3 py-2 text-xs text-slate-500">
          Chưa có câu hỏi Public — chưa mở nút thi thử.
        </p>
      )}
      {error && (
        <div className="mt-3 rounded-md bg-red-50 px-3 py-2 text-sm text-red-700">{error}</div>
      )}

      <button
        onClick={() => {
          setError(null)
          startMutation.mutate()
        }}
        disabled={disabled || startMutation.isPending}
        className="mt-4 w-full rounded-md bg-indigo-600 px-4 py-2.5 text-sm font-medium text-white hover:bg-indigo-700 disabled:opacity-50"
      >
        {startMutation.isPending
          ? 'Đang tạo bộ đề…'
          : remaining <= 0
            ? 'Đã dùng hết lần thi thử hôm nay'
            : 'Bắt đầu thi thử'}
      </button>
    </div>
  )
}

function JoinCard() {
  const navigate = useNavigate()
  const [code, setCode] = useState('')
  const [password, setPassword] = useState('')
  const [error, setError] = useState<string | null>(null)

  const joinMutation = useMutation({
    mutationFn: () =>
      api<{ attemptId: number }>(`/api/exams/join/${code.trim().toUpperCase()}`, {
        method: 'POST',
        body: JSON.stringify({ password }),
      }),
    onSuccess: (data) => navigate(`/exams/take/${data.attemptId}`),
    onError: (err) => setError(readError(err)),
  })

  const submit = (event: FormEvent) => {
    event.preventDefault()
    setError(null)
    if (!code.trim() || !password) {
      setError('Nhập mã phòng và mật khẩu')
      return
    }
    joinMutation.mutate()
  }

  return (
    <div className="mx-auto max-w-md rounded-xl border border-slate-200 bg-white p-6">
      <h2 className="text-lg font-semibold">Vào phòng thi</h2>
      <p className="mt-1 text-sm text-slate-500">
        Nhập mã phòng và mật khẩu do giáo viên cấp.
      </p>
      <form onSubmit={submit} className="mt-4 space-y-3">
        <div>
          <label className="mb-1 block text-sm font-medium text-slate-700">Mã phòng</label>
          <input
            className={`${inputClass} text-center font-mono text-lg tracking-widest uppercase`}
            value={code}
            onChange={(e) => setCode(e.target.value.toUpperCase())}
            placeholder="VD: K7M2QX"
            maxLength={16}
            autoFocus
          />
        </div>
        <div>
          <label className="mb-1 block text-sm font-medium text-slate-700">Mật khẩu</label>
          <input
            type="password"
            className={inputClass}
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            placeholder="Mật khẩu phòng thi"
          />
        </div>
        {error && (
          <div className="rounded-md bg-red-50 px-3 py-2 text-sm text-red-700">{error}</div>
        )}
        <button
          type="submit"
          disabled={joinMutation.isPending}
          className="w-full rounded-md bg-indigo-600 px-4 py-2 text-sm font-medium text-white hover:bg-indigo-700 disabled:opacity-50"
        >
          {joinMutation.isPending ? 'Đang vào phòng…' : 'Vào phòng thi'}
        </button>
      </form>
    </div>
  )
}

function RoomRow({ room, onChanged }: { room: ExamRoomDto; onChanged: () => void }) {
  const [copied, setCopied] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const closeMutation = useMutation({
    mutationFn: () => api(`/api/exams/${room.id}/close`, { method: 'POST' }),
    onSuccess: onChanged,
    onError: (err) => setError(readError(err)),
  })

  const copyCode = async () => {
    try {
      await navigator.clipboard.writeText(room.code)
      setCopied(true)
      setTimeout(() => setCopied(false), 1500)
    } catch {
      setError('Không sao chép được mã phòng')
    }
  }

  const confirmClose = () => {
    if (window.confirm('Đóng phòng ngay? Mọi bài làm dở dang sẽ được tự nộp.')) {
      closeMutation.mutate()
    }
  }

  return (
    <tr className="border-t border-slate-100 align-top">
      <td className="px-4 py-3">
        <button
          onClick={copyCode}
          title="Nhấn để sao chép mã"
          className="rounded-md border border-dashed border-indigo-300 bg-indigo-50 px-2 py-1 font-mono text-sm font-semibold tracking-widest text-indigo-700 hover:bg-indigo-100"
        >
          {copied ? 'Đã chép ✓' : room.code}
        </button>
      </td>
      <td className="px-4 py-3">
        <div className="font-medium">{room.title}</div>
        <div className="mt-0.5 text-xs text-slate-500">
          {room.questionCount} câu · {room.durationMinutes} phút
          {room.shuffleQuestions && ' · xáo câu'}
          {room.shuffleOptions && ' · xáo phương án'}
        </div>
      </td>
      <td className="px-4 py-3 text-sm text-slate-600">{formatRange(room.opensAt, room.closesAt)}</td>
      <td className="px-4 py-3 text-sm text-slate-600">{room.attemptCount} HS</td>
      <td className="px-4 py-3">
        <span className={`rounded-full px-2 py-0.5 text-xs font-medium ${STATUS_BADGE[room.status]}`}>
          {STATUS_LABEL[room.status]}
        </span>
      </td>
      <td className="px-4 py-3 text-right">
        <div className="flex justify-end gap-2">
          <Link
            to={`/exams/${room.id}/results`}
            className="rounded-md border border-slate-200 px-3 py-1.5 text-sm text-slate-700 hover:bg-slate-50"
          >
            Kết quả
          </Link>
          {room.status !== 'Closed' && (
            <button
              onClick={confirmClose}
              disabled={closeMutation.isPending}
              className="rounded-md border border-red-200 px-3 py-1.5 text-sm text-red-600 hover:bg-red-50 disabled:opacity-50"
            >
              Đóng phòng
            </button>
          )}
        </div>
        {error && <div className="mt-1 text-xs text-red-600">{error}</div>}
      </td>
    </tr>
  )
}

export function ExamsPage() {
  const { user } = useAuth()
  const queryClient = useQueryClient()
  const canManage = user?.roles.some((r) => r === 'Teacher' || r === 'Admin') ?? false

  const roomsQuery = useQuery({
    queryKey: ['exams'],
    queryFn: () => api<ExamRoomDto[]>('/api/exams'),
    enabled: canManage,
  })

  const invalidate = () => void queryClient.invalidateQueries({ queryKey: ['exams'] })

  if (!canManage) {
    return (
      <div>
        <h1 className="mb-1 text-xl font-bold">Phòng thi</h1>
        <p className="mb-6 text-sm text-slate-500">
          Thi thử hoặc nhập mã phòng của giáo viên để làm bài.
        </p>
        <MockCard />
        <JoinCard />
      </div>
    )
  }

  const rooms = roomsQuery.data ?? []

  return (
    <div>
      <div className="mb-6 flex items-center justify-between">
        <div>
          <h1 className="text-xl font-bold">Phòng thi</h1>
          <p className="mt-1 text-sm text-slate-500">
            Tạo phòng, chọn câu từ ngân hàng, đặt mật khẩu và theo dõi kết quả.
          </p>
        </div>
        <Link
          to="/exams/new"
          className="rounded-md bg-indigo-600 px-4 py-2 text-sm font-medium text-white hover:bg-indigo-700"
        >
          + Tạo phòng thi
        </Link>
      </div>

      {roomsQuery.isError && (
        <div className="mb-4 rounded-md bg-red-50 px-4 py-3 text-sm text-red-700">
          {readError(roomsQuery.error)}
        </div>
      )}

      {rooms.length === 0 && !roomsQuery.isLoading ? (
        <div className="rounded-xl border border-dashed border-slate-300 bg-white p-10 text-center text-slate-500">
          Chưa có phòng thi nào. Bấm <strong>“Tạo phòng thi”</strong> để bắt đầu.
        </div>
      ) : (
        <div className="overflow-x-auto rounded-xl border border-slate-200 bg-white">
          <table className="w-full min-w-[760px] text-sm">
            <thead>
              <tr className="bg-slate-50 text-left text-xs font-semibold uppercase text-slate-500">
                <th className="px-4 py-3">Mã phòng</th>
                <th className="px-4 py-3">Phòng thi</th>
                <th className="px-4 py-3">Thời gian</th>
                <th className="px-4 py-3">Bài nộp</th>
                <th className="px-4 py-3">Trạng thái</th>
                <th className="px-4 py-3 text-right">Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {rooms.map((room) => (
                <RoomRow key={room.id} room={room} onChanged={invalidate} />
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  )
}
