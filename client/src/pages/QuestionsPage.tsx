import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef, useState, type FormEvent } from 'react'
import { api, ApiError } from '../lib/api'
import { useAuth } from '../auth/AuthContext'
import { MathText } from '../components/MathText'

interface OptionDto {
  id: number
  order: number
  text: string
  correct: boolean | null
}

interface QuestionDto {
  id: number
  type: string
  domain: string
  statement: string
  solution: string | null
  correctValue: string | null
  difficulty: string
  visibility: string
  folderId: number | null
  folderName: string | null
  options: OptionDto[]
  answersVisible: boolean
  isOwner: boolean
  createdAt: string
  updatedAt: string
}

interface QuestionList {
  total: number
  page: number
  size: number
  items: QuestionDto[]
}

interface FolderDto {
  id: number
  name: string
}

interface DraftOption {
  text: string
  correct: boolean
}

interface Draft {
  id: number | null
  type: string
  domain: string
  statement: string
  solution: string
  correctValue: string
  difficulty: string
  visibility: string
  folderId: string
  options: DraftOption[]
}

const DOMAINS: Record<string, string> = {
  KhaoSatHamSo: 'Khảo sát hàm số',
  HamSoMuiLog: 'Hàm số mũ – logarit',
  NguyenHamTichPhan: 'Nguyên hàm – Tích phân',
  SoPhuc: 'Số phức',
  LuongGiac: 'Lượng giác',
  ToHopXacSuat: 'Tổ hợp & xác suất',
  CapSo: 'Cấp số nhân / cộng',
  DaySo: 'Dãy số',
  KhoiDaDien: 'Khối đa diện',
  KhoiTronXoay: 'Khối tròn xoay',
  HinhHocKhongGian: 'Hình học không gian',
  HinhOxyz: 'Hình Oxyz',
}

const TYPE_LABEL: Record<string, string> = {
  SingleChoice: 'Trắc nghiệm',
  TrueFalse: 'Đúng/Sai',
  NumberInput: 'Trả lời ngắn',
}

const DIFF_LABEL: Record<string, string> = { Easy: 'Dễ', Medium: 'Vừa', Hard: 'Khó' }

const TYPE_BADGE: Record<string, string> = {
  SingleChoice: 'bg-indigo-100 text-indigo-700',
  TrueFalse: 'bg-amber-100 text-amber-700',
  NumberInput: 'bg-emerald-100 text-emerald-700',
}

const inputClass =
  'w-full rounded-md border border-slate-300 px-3 py-2 text-sm focus:border-indigo-500 focus:outline-none focus:ring-1 focus:ring-indigo-500'

function readError(err: unknown): string {
  if (err instanceof ApiError) return err.serverMessage ?? `Lỗi ${err.status}`
  return 'Không kết nối được máy chủ'
}

function newOptions(type: string): DraftOption[] {
  if (type === 'NumberInput') return []
  return Array.from({ length: 4 }, () => ({ text: '', correct: false }))
}

function draftFrom(q: QuestionDto): Draft {
  return {
    id: q.id,
    type: q.type,
    domain: q.domain,
    statement: q.statement,
    solution: q.solution ?? '',
    correctValue: q.correctValue ?? '',
    difficulty: q.difficulty,
    visibility: q.visibility,
    folderId: q.folderId ? String(q.folderId) : '',
    options:
      q.type === 'NumberInput'
        ? []
        : q.options.map((o) => ({ text: o.text, correct: o.correct ?? false })),
  }
}

function emptyDraft(): Draft {
  return {
    id: null,
    type: 'SingleChoice',
    domain: 'KhaoSatHamSo',
    statement: '',
    solution: '',
    correctValue: '',
    difficulty: 'Easy',
    visibility: 'Private',
    folderId: '',
    options: newOptions('SingleChoice'),
  }
}

function QuestionPreview({ draft }: { draft: Draft }) {
  const letters = ['A', 'B', 'C', 'D']
  return (
    <div className="rounded-lg border border-slate-200 bg-slate-50 p-4">
      <div className="mb-2 text-xs font-semibold uppercase text-slate-400">Xem trước (học sinh thấy)</div>
      <MathText text={draft.statement || '*Chưa có nội dung*'} />
      {draft.type === 'SingleChoice' && (
        <ol className="mt-3 space-y-1.5">
          {draft.options.map((o, i) => (
            <li key={i} className="flex gap-2 text-sm">
              <span className="font-semibold">{letters[i]}.</span>
              <MathText text={o.text || '…'} />
            </li>
          ))}
        </ol>
      )}
      {draft.type === 'TrueFalse' && (
        <ol className="mt-3 list-alpha space-y-1.5">
          {draft.options.map((o, i) => (
            <li key={i} className="text-sm">
              <MathText text={o.text || '…'} />
            </li>
          ))}
        </ol>
      )}
      {draft.type === 'NumberInput' && (
        <div className="mt-3 rounded-md border border-dashed border-slate-300 px-3 py-2 text-sm text-slate-500">
          Ô trả lời ngắn
        </div>
      )}
    </div>
  )
}

export function QuestionsPage() {
  const { user } = useAuth()
  const queryClient = useQueryClient()
  const canManage = user?.roles.some((r) => r === 'Teacher' || r === 'Admin') ?? false

  const [search, setSearch] = useState('')
  const [searchInput, setSearchInput] = useState('')
  const [typeFilter, setTypeFilter] = useState('')
  const [domainFilter, setDomainFilter] = useState('')
  const [difficultyFilter, setDifficultyFilter] = useState('')
  const [selectedFolder, setSelectedFolder] = useState<number | null>(null)
  const [page, setPage] = useState(1)
  const [error, setError] = useState<string | null>(null)

  const [selected, setSelected] = useState<number[]>([])
  const [draft, setDraft] = useState<Draft | null>(null)
  const [viewing, setViewing] = useState<QuestionDto | null>(null)
  const [newFolderName, setNewFolderName] = useState('')
  const statementRef = useRef<HTMLTextAreaElement>(null)
  const imageInputRef = useRef<HTMLInputElement>(null)

  const questionsQuery = useQuery({
    queryKey: ['questions', search, typeFilter, domainFilter, difficultyFilter, selectedFolder, page],
    queryFn: () => {
      const params = new URLSearchParams({ page: String(page), size: '20' })
      if (search) params.set('q', search)
      if (typeFilter) params.set('type', typeFilter)
      if (domainFilter) params.set('domain', domainFilter)
      if (difficultyFilter) params.set('difficulty', difficultyFilter)
      if (selectedFolder !== null) params.set('folderId', String(selectedFolder))
      return api<QuestionList>(`/api/questions?${params.toString()}`)
    },
  })

  const foldersQuery = useQuery({
    queryKey: ['question-folders'],
    queryFn: () => api<FolderDto[]>('/api/questions/folders'),
  })

  const invalidate = () => {
    void queryClient.invalidateQueries({ queryKey: ['questions'] })
    void queryClient.invalidateQueries({ queryKey: ['question-folders'] })
  }

  const handleMutationError = (err: unknown) => setError(readError(err))

  const saveMutation = useMutation({
    mutationFn: (d: Draft) => {
      const payload = {
        type: d.type,
        domain: d.domain,
        statement: d.statement,
        solution: d.solution.trim() || null,
        correctValue: d.type === 'NumberInput' ? d.correctValue : null,
        difficulty: d.difficulty,
        visibility: d.visibility,
        folderId: d.folderId ? Number(d.folderId) : null,
        options: d.type === 'NumberInput' ? [] : d.options,
      }
      return d.id === null
        ? api('/api/questions', { method: 'POST', body: JSON.stringify(payload) })
        : api(`/api/questions/${d.id}`, { method: 'PUT', body: JSON.stringify(payload) })
    },
    onSuccess: () => {
      invalidate()
      setDraft(null)
      setError(null)
    },
    onError: handleMutationError,
  })

  const deleteMutation = useMutation({
    mutationFn: (id: number) => api(`/api/questions/${id}`, { method: 'DELETE' }),
    onSuccess: () => {
      invalidate()
      setSelected([])
      setError(null)
    },
    onError: handleMutationError,
  })

  const bulkDeleteMutation = useMutation({
    mutationFn: (ids: number[]) =>
      api('/api/questions/bulk', { method: 'POST', body: JSON.stringify({ ids, delete: true }) }),
    onSuccess: () => {
      invalidate()
      setSelected([])
      setError(null)
    },
    onError: handleMutationError,
  })

  const createFolderMutation = useMutation({
    mutationFn: (name: string) =>
      api('/api/questions/folders', { method: 'POST', body: JSON.stringify({ name }) }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['question-folders'] })
      setNewFolderName('')
    },
    onError: handleMutationError,
  })

  const deleteFolderMutation = useMutation({
    mutationFn: (id: number) => api(`/api/questions/folders/${id}`, { method: 'DELETE' }),
    onSuccess: () => {
      invalidate()
      setSelectedFolder(null)
    },
    onError: handleMutationError,
  })

  const imageMutation = useMutation({
    mutationFn: (file: File) => {
      const form = new FormData()
      form.append('file', file)
      return api<{ url: string }>('/api/question-images', { method: 'POST', body: form })
    },
    onSuccess: (data) => {
      if (draft) {
        setDraft({ ...draft, statement: `${draft.statement}\n\n![ảnh](${data.url})\n\n` })
      }
    },
    onError: handleMutationError,
  })

  const appendToStatement = (snippet: string) => {
    if (!draft) return
    setDraft({ ...draft, statement: `${draft.statement}${snippet}` })
    requestAnimationFrame(() => statementRef.current?.focus())
  }

  const setOptionCorrect = (index: number) => {
    if (!draft) return
    setDraft({
      ...draft,
      options: draft.options.map((o, i) => ({ ...o, correct: i === index })),
    })
  }

  const submitDraft = (e: FormEvent) => {
    e.preventDefault()
    if (draft) saveMutation.mutate(draft)
  }

  const questions = questionsQuery.data
  const totalPages = questions ? Math.max(1, Math.ceil(questions.total / questions.size)) : 1
  const letters = ['A', 'B', 'C', 'D']

  const toggleSelect = (id: number) =>
    setSelected((prev) => (prev.includes(id) ? prev.filter((x) => x !== id) : [...prev, id]))

  return (
    <div>
      <div className="mb-5 flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-xl font-bold">Ngân hàng câu hỏi</h1>
          <p className="mt-1 text-sm text-slate-500">{questions?.total ?? 0} câu hỏi</p>
        </div>
        <div className="flex gap-2">
          {canManage && selected.length > 0 && (
            <button
              onClick={() => {
                if (window.confirm(`Xoá ${selected.length} câu đã chọn?`))
                  bulkDeleteMutation.mutate(selected)
              }}
              className="rounded-md border border-red-200 px-4 py-2 text-sm font-medium text-red-600 hover:bg-red-50"
            >
              Xoá {selected.length} đã chọn
            </button>
          )}
          {canManage && (
            <button
              onClick={() => { setDraft(emptyDraft()); setError(null) }}
              className="rounded-md bg-indigo-600 px-4 py-2 text-sm font-semibold text-white hover:bg-indigo-500"
            >
              + Tạo câu hỏi
            </button>
          )}
        </div>
      </div>

      {error && (
        <div className="mb-4 rounded-md border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-700">
          {error} <button className="underline" onClick={() => setError(null)}>đóng</button>
        </div>
      )}

      <div className="flex gap-6">
        {canManage && (
          <aside className="w-48 shrink-0">
            <button
              onClick={() => { setSelectedFolder(null); setPage(1) }}
              className={`mb-1 block w-full rounded-md px-3 py-2 text-left text-sm ${
                selectedFolder === null
                  ? 'bg-indigo-50 font-medium text-indigo-700'
                  : 'text-slate-600 hover:bg-slate-100'
              }`}
            >
              📂 Tất cả
            </button>
            {foldersQuery.data?.map((folder) => (
              <div key={folder.id} className="group flex items-center">
                <button
                  onClick={() => { setSelectedFolder(folder.id); setPage(1) }}
                  className={`flex-1 rounded-md px-3 py-2 text-left text-sm ${
                    selectedFolder === folder.id
                      ? 'bg-indigo-50 font-medium text-indigo-700'
                      : 'text-slate-600 hover:bg-slate-100'
                  }`}
                >
                  📁 {folder.name}
                </button>
                <button
                  onClick={() => deleteFolderMutation.mutate(folder.id)}
                  className="hidden pr-2 text-xs text-slate-400 hover:text-red-600 group-hover:block"
                >
                  ✕
                </button>
              </div>
            ))}
            <form
              onSubmit={(e) => {
                e.preventDefault()
                if (newFolderName.trim()) createFolderMutation.mutate(newFolderName.trim())
              }}
              className="mt-3"
            >
              <input
                value={newFolderName}
                onChange={(e) => setNewFolderName(e.target.value)}
                placeholder="+ Folder mới"
                className="w-full rounded-md border border-slate-300 px-2 py-1.5 text-xs"
              />
            </form>
          </aside>
        )}

        <div className="min-w-0 flex-1">
          <div className="mb-3 flex flex-wrap gap-2">
            <form
              onSubmit={(e) => {
                e.preventDefault()
                setSearch(searchInput.trim())
                setPage(1)
              }}
            >
              <input
                value={searchInput}
                onChange={(e) => setSearchInput(e.target.value)}
                placeholder="Tìm nội dung…"
                className="w-52 rounded-md border border-slate-300 px-3 py-2 text-sm"
              />
            </form>
            <select
              value={typeFilter}
              onChange={(e) => { setTypeFilter(e.target.value); setPage(1) }}
              className="rounded-md border border-slate-300 px-3 py-2 text-sm"
            >
              <option value="">Mọi kiểu</option>
              {Object.entries(TYPE_LABEL).map(([value, label]) => (
                <option key={value} value={value}>{label}</option>
              ))}
            </select>
            <select
              value={domainFilter}
              onChange={(e) => { setDomainFilter(e.target.value); setPage(1) }}
              className="rounded-md border border-slate-300 px-3 py-2 text-sm"
            >
              <option value="">Mọi mảng</option>
              {Object.entries(DOMAINS).map(([value, label]) => (
                <option key={value} value={value}>{label}</option>
              ))}
            </select>
            <select
              value={difficultyFilter}
              onChange={(e) => { setDifficultyFilter(e.target.value); setPage(1) }}
              className="rounded-md border border-slate-300 px-3 py-2 text-sm"
            >
              <option value="">Mọi độ khó</option>
              {Object.entries(DIFF_LABEL).map(([value, label]) => (
                <option key={value} value={value}>{label}</option>
              ))}
            </select>
          </div>

          {questionsQuery.isLoading && <p className="text-sm text-slate-400">Đang tải…</p>}

          <div className="overflow-x-auto rounded-xl border border-slate-200 bg-white">
            <table className="w-full text-sm">
              <thead className="border-b border-slate-200 bg-slate-50 text-left text-xs font-semibold uppercase text-slate-500">
                <tr>
                  {canManage && <th className="w-8 px-3 py-3" />}
                  <th className="px-4 py-3">Nội dung</th>
                  <th className="px-3 py-3">Kiểu</th>
                  <th className="px-3 py-3">Mảng</th>
                  <th className="px-3 py-3">Khó</th>
                  <th className="px-3 py-3">Xem</th>
                  {canManage && <th className="px-3 py-3 text-right">Thao tác</th>}
                </tr>
              </thead>
              <tbody>
                {questions?.items.map((q) => (
                  <tr key={q.id} className="border-b border-slate-100 last:border-0 hover:bg-slate-50/60">
                    {canManage && (
                      <td className="px-3 py-3">
                        <input
                          type="checkbox"
                          checked={selected.includes(q.id)}
                          onChange={() => toggleSelect(q.id)}
                        />
                      </td>
                    )}
                    <td className="max-w-md px-4 py-3">
                      <button
                        onClick={() => setViewing(q)}
                        className="line-clamp-2 text-left hover:text-indigo-600"
                        title="Xem"
                      >
                        {q.statement.replace(/\$\$[\s\S]*?\$\$/g, '⋯').replace(/\$[^$]*\$/g, '⋯').slice(0, 140)}
                      </button>
                      {q.folderName && <span className="ml-2 text-xs text-slate-400">📁 {q.folderName}</span>}
                    </td>
                    <td className="px-3 py-3">
                      <span className={`rounded-full px-2 py-0.5 text-xs font-medium ${TYPE_BADGE[q.type]}`}>
                        {TYPE_LABEL[q.type]}
                      </span>
                    </td>
                    <td className="px-3 py-3 text-xs text-slate-500">{DOMAINS[q.domain]}</td>
                    <td className="px-3 py-3 text-xs text-slate-500">{DIFF_LABEL[q.difficulty]}</td>
                    <td className="px-3 py-3 text-xs">
                      <span className={q.visibility === 'Public' ? 'text-emerald-600' : 'text-slate-400'}>
                        {q.visibility === 'Public' ? 'Công khai' : 'Riêng'}
                      </span>
                    </td>
                    {canManage && (
                      <td className="px-3 py-3 text-right whitespace-nowrap">
                        {q.isOwner && (
                          <>
                            <button
                              onClick={() => { setDraft(draftFrom(q)); setError(null) }}
                              className="mr-3 text-indigo-600 hover:underline"
                            >
                              Sửa
                            </button>
                            <button
                              onClick={() => {
                                if (window.confirm('Xoá câu hỏi này?')) deleteMutation.mutate(q.id)
                              }}
                              className="text-red-600 hover:underline"
                            >
                              Xoá
                            </button>
                          </>
                        )}
                      </td>
                    )}
                  </tr>
                ))}
                {!questionsQuery.isLoading && questions?.items.length === 0 && (
                  <tr>
                    <td colSpan={7} className="px-4 py-8 text-center text-sm text-slate-400">
                      Không có câu hỏi nào
                    </td>
                  </tr>
                )}
              </tbody>
            </table>
          </div>

          <div className="mt-3 flex items-center justify-between text-sm text-slate-500">
            <span>
              Trang {page}/{totalPages}
            </span>
            <div className="flex gap-2">
              <button
                disabled={page <= 1}
                onClick={() => setPage(page - 1)}
                className="rounded-md border border-slate-300 px-3 py-1.5 disabled:opacity-40"
              >
                ← Trước
              </button>
              <button
                disabled={page >= totalPages}
                onClick={() => setPage(page + 1)}
                className="rounded-md border border-slate-300 px-3 py-1.5 disabled:opacity-40"
              >
                Sau →
              </button>
            </div>
          </div>
        </div>
      </div>

      {viewing && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4" onClick={() => setViewing(null)}>
          <div
            onClick={(e) => e.stopPropagation()}
            className="max-h-[85vh] w-full max-w-2xl overflow-y-auto rounded-xl bg-white p-6 shadow-xl"
          >
            <div className="mb-3 flex items-center justify-between">
              <span className={`rounded-full px-2 py-0.5 text-xs font-medium ${TYPE_BADGE[viewing.type]}`}>
                {TYPE_LABEL[viewing.type]} · {DOMAINS[viewing.domain]}
              </span>
              <button onClick={() => setViewing(null)} className="text-slate-400 hover:text-slate-600">✕</button>
            </div>
            <MathText text={viewing.statement} />
            {viewing.type === 'SingleChoice' && (
              <ol className="mt-4 space-y-2">
                {viewing.options.map((o, i) => (
                  <li key={o.id} className="flex items-start gap-2 rounded-md border border-slate-200 p-2 text-sm">
                    <span className="font-semibold">{letters[i]}.</span>
                    <MathText text={o.text} />
                    {viewing.answersVisible && o.correct && <span className="ml-auto text-emerald-600">✓</span>}
                  </li>
                ))}
              </ol>
            )}
            {viewing.type === 'TrueFalse' && (
              <ol className="mt-4 list-alpha space-y-2">
                {viewing.options.map((o) => (
                  <li key={o.id} className="flex items-start gap-2 rounded-md border border-slate-200 p-2 text-sm">
                    <MathText text={o.text} />
                    {viewing.answersVisible && (
                      <span className={`ml-auto font-medium ${o.correct ? 'text-emerald-600' : 'text-red-500'}`}>
                        {o.correct ? 'Đúng' : 'Sai'}
                      </span>
                    )}
                  </li>
                ))}
              </ol>
            )}
            {viewing.type === 'NumberInput' && (
              <div className="mt-4 rounded-md border border-dashed border-slate-300 px-3 py-2 text-sm text-slate-500">
                Ô trả lời ngắn
                {viewing.answersVisible && viewing.correctValue && (
                  <span className="ml-2 font-medium text-emerald-600">Đáp án: {viewing.correctValue}</span>
                )}
              </div>
            )}
            {viewing.answersVisible && viewing.solution && (
              <div className="mt-4 rounded-lg bg-emerald-50 p-3">
                <div className="mb-1 text-xs font-semibold uppercase text-emerald-600">Lời giải</div>
                <MathText text={viewing.solution} />
              </div>
            )}
          </div>
        </div>
      )}

      {draft && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4" onClick={() => setDraft(null)}>
          <form
            onSubmit={submitDraft}
            onClick={(e) => e.stopPropagation()}
            className="max-h-[92vh] w-full max-w-5xl overflow-y-auto rounded-xl bg-white p-6 shadow-xl"
          >
            <div className="mb-4 flex items-center justify-between">
              <h2 className="font-semibold">{draft.id === null ? 'Tạo câu hỏi' : `Sửa câu hỏi #${draft.id}`}</h2>
              <button type="button" onClick={() => setDraft(null)} className="text-slate-400 hover:text-slate-600">✕</button>
            </div>

            <div className="grid gap-6 lg:grid-cols-2">
              <div className="space-y-3">
                <div className="flex gap-3">
                  <label className="flex-1 text-sm">
                    Kiểu câu
                    <select
                      value={draft.type}
                      onChange={(e) =>
                        setDraft({ ...draft, type: e.target.value, options: newOptions(e.target.value) })
                      }
                      className={inputClass}
                    >
                      {Object.entries(TYPE_LABEL).map(([value, label]) => (
                        <option key={value} value={value}>{label}</option>
                      ))}
                    </select>
                  </label>
                  <label className="flex-1 text-sm">
                    Mảng kiến thức *
                    <select
                      value={draft.domain}
                      onChange={(e) => setDraft({ ...draft, domain: e.target.value })}
                      className={inputClass}
                    >
                      {Object.entries(DOMAINS).map(([value, label]) => (
                        <option key={value} value={value}>{label}</option>
                      ))}
                    </select>
                  </label>
                </div>

                <div>
                  <div className="mb-1 flex flex-wrap items-center gap-1 text-xs">
                    {[
                      ['$$..$$', '\n$$  $$\n'],
                      ['frac', '\\frac{}{}'],
                      ['√', '\\sqrt{}'],
                      ['x²', '^{2}'],
                      ['π', '\\pi '],
                      ['α', '\\alpha '],
                      ['≤', '\\le '],
                      ['≠', '\\ne '],
                    ].map(([label, snippet]) => (
                      <button
                        key={label}
                        type="button"
                        onClick={() => appendToStatement(snippet)}
                        className="rounded border border-slate-200 px-1.5 py-0.5 hover:bg-slate-100"
                      >
                        {label}
                      </button>
                    ))}
                    <button
                      type="button"
                      onClick={() => imageInputRef.current?.click()}
                      className="rounded border border-slate-200 px-1.5 py-0.5 hover:bg-slate-100"
                    >
                      🖼 Ảnh
                    </button>
                    <input
                      ref={imageInputRef}
                      type="file"
                      accept=".png,.jpg,.jpeg,.webp"
                      className="hidden"
                      onChange={(e) => {
                        const file = e.target.files?.[0]
                        if (file) imageMutation.mutate(file)
                        e.target.value = ''
                      }}
                    />
                  </div>
                  <textarea
                    ref={statementRef}
                    value={draft.statement}
                    onChange={(e) => setDraft({ ...draft, statement: e.target.value })}
                    placeholder="Nội dung câu hỗ trợ Markdown + KaTeX ($$...$$)"
                    rows={7}
                    className={inputClass}
                  />
                </div>

                {draft.type === 'SingleChoice' && (
                  <div className="space-y-2">
                    <div className="text-xs font-semibold uppercase text-slate-500">
                      4 phương án — chọn đáp án đúng
                    </div>
                    {draft.options.map((o, i) => (
                      <div key={i} className="flex items-center gap-2">
                        <input
                          type="radio"
                          name="correct-option"
                          checked={o.correct}
                          onChange={() => setOptionCorrect(i)}
                          title="Đáp án đúng"
                        />
                        <span className="w-4 text-sm font-semibold">{letters[i]}</span>
                        <input
                          value={o.text}
                          onChange={(e) =>
                            setDraft({
                              ...draft,
                              options: draft.options.map((x, j) =>
                                j === i ? { ...x, text: e.target.value } : x,
                              ),
                            })
                          }
                          placeholder={`Phương án ${letters[i]}`}
                          className={inputClass}
                        />
                      </div>
                    ))}
                  </div>
                )}

                {draft.type === 'TrueFalse' && (
                  <div className="space-y-2">
                    <div className="text-xs font-semibold uppercase text-slate-500">
                      4 ý — chọn Đúng/Sai cho từng ý
                    </div>
                    {draft.options.map((o, i) => (
                      <div key={i} className="flex items-center gap-2">
                        <span className="text-sm font-semibold">({String.fromCharCode(97 + i)})</span>
                        <input
                          value={o.text}
                          onChange={(e) =>
                            setDraft({
                              ...draft,
                              options: draft.options.map((x, j) =>
                                j === i ? { ...x, text: e.target.value } : x,
                              ),
                            })
                          }
                          placeholder={`Ý ${i + 1}`}
                          className={inputClass}
                        />
                        <div className="flex gap-1 text-xs">
                          <button
                            type="button"
                            onClick={() =>
                              setDraft({
                                ...draft,
                                options: draft.options.map((x, j) =>
                                  j === i ? { ...x, correct: true } : x,
                                ),
                              })
                            }
                            className={`rounded px-2 py-1.5 ${o.correct ? 'bg-emerald-600 text-white' : 'bg-slate-100 text-slate-600'}`}
                          >
                            Đúng
                          </button>
                          <button
                            type="button"
                            onClick={() =>
                              setDraft({
                                ...draft,
                                options: draft.options.map((x, j) =>
                                  j === i ? { ...x, correct: false } : x,
                                ),
                              })
                            }
                            className={`rounded px-2 py-1.5 ${!o.correct ? 'bg-red-600 text-white' : 'bg-slate-100 text-slate-600'}`}
                          >
                            Sai
                          </button>
                        </div>
                      </div>
                    ))}
                  </div>
                )}

                {draft.type === 'NumberInput' && (
                  <label className="block text-sm">
                    Đáp án (tối đa 50 ký tự)
                    <input
                      value={draft.correctValue}
                      onChange={(e) => setDraft({ ...draft, correctValue: e.target.value })}
                      placeholder="VD: 0.5  (chấp nhận 0,5)"
                      maxLength={50}
                      className={inputClass}
                    />
                  </label>
                )}

                <label className="block text-sm">
                  Lời giải (tùy chọn — hiển thị cho giáo viên)
                  <textarea
                    value={draft.solution}
                    onChange={(e) => setDraft({ ...draft, solution: e.target.value })}
                    rows={3}
                    className={inputClass}
                  />
                </label>

                <div className="flex gap-3">
                  <label className="flex-1 text-sm">
                    Độ khó
                    <select
                      value={draft.difficulty}
                      onChange={(e) => setDraft({ ...draft, difficulty: e.target.value })}
                      className={inputClass}
                    >
                      {Object.entries(DIFF_LABEL).map(([value, label]) => (
                        <option key={value} value={value}>{label}</option>
                      ))}
                    </select>
                  </label>
                  <label className="flex-1 text-sm">
                    Folder
                    <select
                      value={draft.folderId}
                      onChange={(e) => setDraft({ ...draft, folderId: e.target.value })}
                      className={inputClass}
                    >
                      <option value="">— Không —</option>
                      {foldersQuery.data?.map((f) => (
                        <option key={f.id} value={f.id}>{f.name}</option>
                      ))}
                    </select>
                  </label>
                  <label className="flex-1 text-sm">
                    Hiển thị
                    <select
                      value={draft.visibility}
                      onChange={(e) => setDraft({ ...draft, visibility: e.target.value })}
                      className={inputClass}
                    >
                      <option value="Private">Riêng tư</option>
                      <option value="Public">Công khai</option>
                    </select>
                  </label>
                </div>
              </div>

              <div>
                <QuestionPreview draft={draft} />
              </div>
            </div>

            <div className="mt-5 flex justify-end gap-2">
              <button
                type="button"
                onClick={() => setDraft(null)}
                className="rounded-md px-4 py-2 text-sm text-slate-600 hover:bg-slate-100"
              >
                Huỷ
              </button>
              <button
                type="submit"
                disabled={saveMutation.isPending}
                className="rounded-md bg-indigo-600 px-5 py-2 text-sm font-semibold text-white hover:bg-indigo-500 disabled:opacity-50"
              >
                {saveMutation.isPending ? 'Đang lưu…' : 'Lưu câu hỏi'}
              </button>
            </div>
          </form>
        </div>
      )}
    </div>
  )
}
