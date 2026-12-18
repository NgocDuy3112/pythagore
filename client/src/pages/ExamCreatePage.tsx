import { useMutation, useQuery } from '@tanstack/react-query'
import { useMemo, useState, type FormEvent } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { MathText } from '../components/MathText'
import { api, ApiError } from '../lib/api'

interface QuestionListItem {
  id: number
  type: string
  domain: string
  statement: string
  difficulty: string
}

interface QuestionList {
  total: number
  page: number
  size: number
  items: QuestionListItem[]
}

const TYPE_LABEL: Record<string, string> = {
  SingleChoice: 'Trắc nghiệm',
  TrueFalse: 'Đúng/Sai',
  NumberInput: 'Trả lời ngắn',
}

const POLICY_OPTIONS = [
  { value: 'Immediate', label: 'Hiện ngay sau khi nộp' },
  { value: 'AfterClose', label: 'Hiện sau khi đóng phòng' },
  { value: 'Never', label: 'Không hiện (chỉ giáo viên thấy)' },
]

const inputClass =
  'w-full rounded-md border border-slate-300 px-3 py-2 text-sm focus:border-indigo-500 focus:outline-none focus:ring-1 focus:ring-indigo-500'

function readError(err: unknown): string {
  if (err instanceof ApiError) return err.serverMessage ?? `Lỗi ${err.status}`
  return 'Không kết nối được máy chủ'
}

function toLocalInput(date: Date): string {
  const pad = (n: number) => String(n).padStart(2, '0')
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(date.getMinutes())}`
}

function QuestionPicker({
  selected,
  onToggle,
  onClear,
}: {
  selected: number[]
  onToggle: (id: number) => void
  onClear: () => void
}) {
  const [open, setOpen] = useState(false)
  const [search, setSearch] = useState('')
  const [searchInput, setSearchInput] = useState('')
  const [page, setPage] = useState(1)

  const query = useQuery({
    queryKey: ['picker-questions', search, page],
    queryFn: () => {
      const params = new URLSearchParams({ page: String(page), size: '10' })
      if (search) params.set('q', search)
      return api<QuestionList>(`/api/questions?${params.toString()}`)
    },
    enabled: open,
  })

  const total = query.data?.total ?? 0
  const pages = Math.max(1, Math.ceil(total / 10))

  return (
    <>
      <div className="rounded-md border border-slate-200 bg-slate-50 p-3">
        <div className="flex items-center justify-between">
          <span className="text-sm font-medium text-slate-700">
            Đã chọn <strong className="text-indigo-700">{selected.length}</strong> câu
          </span>
          <div className="flex gap-2">
            {selected.length > 0 && (
              <button
                type="button"
                onClick={onClear}
                className="text-xs text-slate-500 hover:text-red-600"
              >
                Xoá hết
              </button>
            )}
            <button
              type="button"
              onClick={() => setOpen(true)}
              className="rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-700 hover:bg-slate-100"
            >
              Chọn câu từ ngân hàng
            </button>
          </div>
        </div>
        {selected.length > 0 && (
          <div className="mt-2 flex flex-wrap gap-1.5">
            {selected.map((id) => (
              <button
                key={id}
                type="button"
                onClick={() => onToggle(id)}
                title="Bỏ chọn"
                className="rounded-full bg-indigo-100 px-2.5 py-0.5 text-xs font-medium text-indigo-700 hover:bg-indigo-200"
              >
                #{id} ✕
              </button>
            ))}
          </div>
        )}
      </div>

      {open && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4">
          <div className="flex max-h-[85vh] w-full max-w-3xl flex-col rounded-xl bg-white shadow-xl">
            <div className="flex items-center justify-between border-b border-slate-200 px-5 py-4">
              <h2 className="font-semibold">Chọn câu hỏi</h2>
              <button onClick={() => setOpen(false)} className="text-slate-400 hover:text-slate-600">
                ✕
              </button>
            </div>
            <form
              onSubmit={(e) => {
                e.preventDefault()
                setSearch(searchInput.trim())
                setPage(1)
              }}
              className="flex gap-2 border-b border-slate-100 px-5 py-3"
            >
              <input
                className={inputClass}
                placeholder="Tìm theo nội dung câu hỏi…"
                value={searchInput}
                onChange={(e) => setSearchInput(e.target.value)}
              />
              <button
                type="submit"
                className="rounded-md border border-slate-300 px-4 text-sm text-slate-700 hover:bg-slate-50"
              >
                Tìm
              </button>
            </form>
            <div className="flex-1 overflow-y-auto px-5 py-3">
              {query.isLoading && <div className="py-8 text-center text-sm text-slate-500">Đang tải…</div>}
              {query.isError && (
                <div className="py-8 text-center text-sm text-red-600">{readError(query.error)}</div>
              )}
              {query.data?.items.map((question) => {
                const checked = selected.includes(question.id)
                return (
                  <label
                    key={question.id}
                    className={`mb-2 flex cursor-pointer gap-3 rounded-lg border p-3 ${
                      checked ? 'border-indigo-400 bg-indigo-50' : 'border-slate-200 hover:bg-slate-50'
                    }`}
                  >
                    <input
                      type="checkbox"
                      checked={checked}
                      onChange={() => onToggle(question.id)}
                      className="mt-1 h-4 w-4 shrink-0 accent-indigo-600"
                    />
                    <div className="min-w-0 flex-1">
                      <div className="flex items-center gap-2 text-xs text-slate-500">
                        <span className="rounded-full bg-slate-100 px-2 py-0.5 font-medium">
                          {TYPE_LABEL[question.type] ?? question.type}
                        </span>
                        <span>#{question.id}</span>
                      </div>
                      <div className="mt-1 line-clamp-2 text-sm text-slate-700">
                        <MathText text={question.statement.slice(0, 300)} />
                      </div>
                    </div>
                  </label>
                )
              })}
              {query.data && query.data.items.length === 0 && (
                <div className="py-8 text-center text-sm text-slate-500">Không có câu phù hợp.</div>
              )}
            </div>
            <div className="flex items-center justify-between border-t border-slate-200 px-5 py-3">
              <span className="text-xs text-slate-500">
                Trang {page}/{pages} · {total} câu
              </span>
              <div className="flex gap-2">
                <button
                  disabled={page <= 1}
                  onClick={() => setPage(page - 1)}
                  className="rounded-md border border-slate-300 px-3 py-1.5 text-sm disabled:opacity-40"
                >
                  Trước
                </button>
                <button
                  disabled={page >= pages}
                  onClick={() => setPage(page + 1)}
                  className="rounded-md border border-slate-300 px-3 py-1.5 text-sm disabled:opacity-40"
                >
                  Sau
                </button>
              </div>
            </div>
          </div>
        </div>
      )}
    </>
  )
}

export function ExamCreatePage() {
  const navigate = useNavigate()

  const [title, setTitle] = useState('')
  const [password, setPassword] = useState('')
  const [opensAt, setOpensAt] = useState(() => toLocalInput(new Date()))
  const [closesAt, setClosesAt] = useState(() =>
    toLocalInput(new Date(Date.now() + 3 * 3600_000)),
  )
  const [duration, setDuration] = useState(45)
  const [shuffleQuestions, setShuffleQuestions] = useState(true)
  const [shuffleOptions, setShuffleOptions] = useState(true)
  const [policy, setPolicy] = useState('Immediate')
  const [selected, setSelected] = useState<number[]>([])
  const [error, setError] = useState<string | null>(null)
  const [created, setCreated] = useState<{ id: number; code: string } | null>(null)

  const createMutation = useMutation({
    mutationFn: () =>
      api<{ id: number; code: string }>('/api/exams', {
        method: 'POST',
        body: JSON.stringify({
          title: title.trim(),
          password,
          opensAt: new Date(opensAt).toISOString(),
          closesAt: new Date(closesAt).toISOString(),
          durationMinutes: Number(duration),
          shuffleQuestions,
          shuffleOptions,
          showResultPolicy: policy,
          questionIds: selected,
        }),
      }),
    onSuccess: (data) => setCreated(data),
    onError: (err) => setError(readError(err)),
  })

  const selectedSet = useMemo(() => new Set(selected), [selected])

  const toggle = (id: number) => {
    setSelected((prev) =>
      prev.includes(id) ? prev.filter((x) => x !== id) : [...prev, id],
    )
  }

  const submit = (event: FormEvent) => {
    event.preventDefault()
    setError(null)
    if (!title.trim()) return setError('Nhập tên phòng thi')
    if (!password) return setError('Phòng thi phải có mật khẩu')
    if (new Date(closesAt) <= new Date(opensAt)) return setError('Giờ đóng phải sau giờ mở')
    if (selected.length === 0) return setError('Chọn ít nhất 1 câu hỏi')
    createMutation.mutate()
  }

  if (created) {
    return (
      <div className="mx-auto max-w-lg rounded-xl border border-emerald-200 bg-white p-8 text-center">
        <div className="text-3xl">🎉</div>
        <h1 className="mt-2 text-xl font-bold">Đã tạo phòng thi</h1>
        <p className="mt-1 text-sm text-slate-500">
          Chia sẻ mã phòng và mật khẩu cho học sinh.
        </p>
        <div className="mt-5 rounded-lg border border-dashed border-indigo-300 bg-indigo-50 py-4">
          <div className="text-xs font-semibold uppercase text-indigo-500">Mã phòng</div>
          <div className="mt-1 font-mono text-4xl font-bold tracking-[0.3em] text-indigo-700">
            {created.code}
          </div>
          <div className="mt-2 text-sm text-slate-600">
            Mật khẩu: <strong className="font-mono">{password}</strong>
          </div>
        </div>
        <div className="mt-6 flex justify-center gap-3">
          <Link
            to="/exams"
            className="rounded-md border border-slate-300 px-4 py-2 text-sm text-slate-700 hover:bg-slate-50"
          >
            Về danh sách
          </Link>
          <button
            onClick={() => navigate(`/exams/${created.id}/results`)}
            className="rounded-md bg-indigo-600 px-4 py-2 text-sm font-medium text-white hover:bg-indigo-700"
          >
            Xem trang phòng thi
          </button>
        </div>
      </div>
    )
  }

  return (
    <div className="mx-auto max-w-2xl">
      <div className="mb-6">
        <Link to="/exams" className="text-sm text-slate-500 hover:text-slate-700">
          ← Phòng thi
        </Link>
        <h1 className="mt-1 text-xl font-bold">Tạo phòng thi</h1>
      </div>

      <form onSubmit={submit} className="space-y-4 rounded-xl border border-slate-200 bg-white p-6">
        <div>
          <label className="mb-1 block text-sm font-medium text-slate-700">Tên phòng thi *</label>
          <input
            className={inputClass}
            value={title}
            onChange={(e) => setTitle(e.target.value)}
            placeholder="VD: Thi thử giữa kỳ I – Toán 12"
            maxLength={200}
          />
        </div>

        <div>
          <label className="mb-1 block text-sm font-medium text-slate-700">Mật khẩu *</label>
          <input
            className={inputClass}
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            placeholder="Học sinh cần mật khẩu này để vào phòng"
            maxLength={128}
          />
        </div>

        <div className="grid gap-4 sm:grid-cols-2">
          <div>
            <label className="mb-1 block text-sm font-medium text-slate-700">Mở phòng</label>
            <input
              type="datetime-local"
              className={inputClass}
              value={opensAt}
              onChange={(e) => setOpensAt(e.target.value)}
            />
          </div>
          <div>
            <label className="mb-1 block text-sm font-medium text-slate-700">Đóng phòng</label>
            <input
              type="datetime-local"
              className={inputClass}
              value={closesAt}
              onChange={(e) => setClosesAt(e.target.value)}
            />
          </div>
        </div>

        <div className="grid gap-4 sm:grid-cols-2">
          <div>
            <label className="mb-1 block text-sm font-medium text-slate-700">
              Thời lượng (phút)
            </label>
            <input
              type="number"
              min={1}
              max={480}
              className={inputClass}
              value={duration}
              onChange={(e) => setDuration(Number(e.target.value))}
            />
          </div>
          <div>
            <label className="mb-1 block text-sm font-medium text-slate-700">Hiển thị kết quả</label>
            <select className={inputClass} value={policy} onChange={(e) => setPolicy(e.target.value)}>
              {POLICY_OPTIONS.map((option) => (
                <option key={option.value} value={option.value}>
                  {option.label}
                </option>
              ))}
            </select>
          </div>
        </div>

        <div className="flex flex-wrap gap-6 text-sm text-slate-700">
          <label className="flex cursor-pointer items-center gap-2">
            <input
              type="checkbox"
              checked={shuffleQuestions}
              onChange={(e) => setShuffleQuestions(e.target.checked)}
              className="h-4 w-4 accent-indigo-600"
            />
            Xáo trộn thứ tự câu (khác nhau từng học sinh)
          </label>
          <label className="flex cursor-pointer items-center gap-2">
            <input
              type="checkbox"
              checked={shuffleOptions}
              onChange={(e) => setShuffleOptions(e.target.checked)}
              className="h-4 w-4 accent-indigo-600"
            />
            Xáo trộn phương án trắc nghiệm
          </label>
        </div>

        <QuestionPicker
          selected={selected}
          onToggle={toggle}
          onClear={() => setSelected([])}
        />
        {selectedSet.size > 0 && (
          <p className="text-xs text-slate-500">
            Đề được đóng băng snapshot — sửa câu trong ngân hàng sau này không đổi đề đã tạo. Câu tự
            xếp theo thứ tự <strong>Trắc nghiệm → Đúng/Sai → Trả lời ngắn</strong> (trong từng kiểu giữ
            thứ tự bạn chọn).
          </p>
        )}

        {error && (
          <div className="rounded-md bg-red-50 px-3 py-2 text-sm text-red-700">{error}</div>
        )}

        <div className="flex gap-3">
          <button
            type="submit"
            disabled={createMutation.isPending}
            className="rounded-md bg-indigo-600 px-5 py-2 text-sm font-medium text-white hover:bg-indigo-700 disabled:opacity-50"
          >
            {createMutation.isPending ? 'Đang tạo…' : 'Tạo phòng thi'}
          </button>
          <Link
            to="/exams"
            className="rounded-md border border-slate-300 px-5 py-2 text-sm text-slate-700 hover:bg-slate-50"
          >
            Huỷ
          </Link>
        </div>
      </form>
    </div>
  )
}
