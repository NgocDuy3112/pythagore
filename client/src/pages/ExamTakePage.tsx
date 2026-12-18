import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useRef, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { MathText } from '../components/MathText'
import { api, apiKeepalive, ApiError } from '../lib/api'

interface StudentOption {
  key: number
  text: string
}

interface StudentQuestion {
  examQuestionId: number
  type: string
  statement: string
  options: StudentOption[]
  yourValue: string | null
  answered: boolean
  isCorrect: boolean | null
  points: number | null
  correctText: string | null
  correctFlags: string | null
}

interface AttemptDto {
  attemptId: number
  roomId: number
  roomTitle: string
  code: string
  status: string
  startedAt: string
  deadlineAt: string
  submittedAt: string | null
  autoSubmitted: boolean
  serverTime: string
  remainingSeconds: number
  resultVisible: boolean
  score: number | null
  answeredCount: number
  questionCount: number
  questions: StudentQuestion[]
}

const LETTERS = ['A', 'B', 'C', 'D']

function readError(err: unknown): string {
  if (err instanceof ApiError) return err.serverMessage ?? `Lỗi ${err.status}`
  return 'Không kết nối được máy chủ'
}

function formatClock(ms: number): string {
  const total = Math.max(0, Math.floor(ms / 1000))
  const h = Math.floor(total / 3600)
  const m = Math.floor((total % 3600) / 60)
  const s = total % 60
  const pad = (n: number) => String(n).padStart(2, '0')
  return h > 0 ? `${h}:${pad(m)}:${pad(s)}` : `${pad(m)}:${pad(s)}`
}

function answerText(question: StudentQuestion, value: string | null): string {
  if (!value) return 'Chưa trả lời'
  if (question.type === 'SingleChoice') {
    const option = question.options.find((o) => o.key === Number(value))
    return option ? option.text : value
  }
  if (question.type === 'TrueFalse') {
    return value
      .split('')
      .map((c) => (c === '1' ? 'Đúng' : c === '0' ? 'Sai' : '—'))
      .join(' · ')
  }
  return value
}

function correctText(question: StudentQuestion): string {
  if (question.type === 'TrueFalse' && question.correctFlags) {
    return question.correctFlags
      .split('')
      .map((c, i) => `ý ${i + 1}: ${c === '1' ? 'Đúng' : 'Sai'}`)
      .join(' · ')
  }
  return question.correctText ?? '—'
}

function ResultView({ data }: { data: AttemptDto }) {
  if (!data.resultVisible) {
    return (
      <div className="mx-auto max-w-lg rounded-xl border border-slate-200 bg-white p-8 text-center">
        <div className="text-3xl">✅</div>
        <h1 className="mt-2 text-xl font-bold">Đã nộp bài</h1>
        <p className="mt-2 text-sm text-slate-500">
          Bài làm của bạn đã được ghi nhận
          {data.autoSubmitted ? ' (hệ thống tự nộp khi hết giờ)' : ''}.
        </p>
        <p className="mt-1 text-sm text-slate-500">
          Kết quả sẽ được công bố theo quy định của giáo viên.
        </p>
        <Link
          to="/"
          className="mt-6 inline-block rounded-md border border-slate-300 px-4 py-2 text-sm text-slate-700 hover:bg-slate-50"
        >
          Về trang chủ
        </Link>
      </div>
    )
  }

  return (
    <div className="mx-auto max-w-3xl">
      <div className="rounded-xl border border-indigo-100 bg-indigo-50 p-6 text-center">
        <div className="text-sm font-medium text-indigo-600">{data.roomTitle}</div>
        <div className="mt-1 text-5xl font-bold text-indigo-700">
          {data.score ?? 0}
          <span className="text-2xl font-medium text-indigo-400">/10</span>
        </div>
        <div className="mt-2 text-sm text-indigo-500">
          Nộp lúc{' '}
          {data.submittedAt
            ? new Date(data.submittedAt).toLocaleString('vi-VN')
            : '—'}
          {data.autoSubmitted && ' · tự nộp khi hết giờ'}
        </div>
      </div>

      <div className="mt-6 space-y-4">
        {data.questions.map((question, index) => (
          <div
            key={question.examQuestionId}
            className={`rounded-xl border bg-white p-4 ${
              question.isCorrect ? 'border-emerald-200' : 'border-red-200'
            }`}
          >
            <div className="flex items-start justify-between gap-3">
              <span className="text-sm font-semibold text-slate-500">Câu {index + 1}</span>
              <span
                className={`rounded-full px-2 py-0.5 text-xs font-medium ${
                  question.isCorrect
                    ? 'bg-emerald-100 text-emerald-700'
                    : 'bg-red-100 text-red-700'
                }`}
              >
                {question.isCorrect ? '✓ Đúng' : '✗ Sai'} · {question.points ?? 0} điểm
              </span>
            </div>
            <div className="mt-2 text-sm text-slate-800">
              <MathText text={question.statement} />
            </div>
            <div className="mt-3 space-y-1 text-sm">
              <div>
                <span className="text-slate-500">Câu trả lời của bạn:{' '}</span>
                <span className={question.isCorrect ? 'text-emerald-700' : 'text-red-600'}>
                  {answerText(question, question.yourValue)}
                </span>
              </div>
              {!question.isCorrect && (
                <div>
                  <span className="text-slate-500">Đáp án đúng:{' '}</span>
                  <span className="font-medium text-slate-800">{correctText(question)}</span>
                </div>
              )}
            </div>
          </div>
        ))}
      </div>

      <div className="mt-6 text-center">
        <Link
          to="/"
          className="rounded-md border border-slate-300 px-5 py-2 text-sm text-slate-700 hover:bg-slate-50"
        >
          Về trang chủ
        </Link>
      </div>
    </div>
  )
}

export function ExamTakePage() {
  const { id } = useParams()
  const queryClient = useQueryClient()

  const query = useQuery({
    queryKey: ['exam-attempt', id],
    queryFn: () => api<AttemptDto>(`/api/exams/attempts/${id}`),
    refetchInterval: (q) => (q.state.data?.status === 'InProgress' ? 20000 : false),
  })

  const data = query.data
  const [answers, setAnswers] = useState<Record<number, string>>({})
  const [hydratedFor, setHydratedFor] = useState<number | null>(null)
  const [current, setCurrent] = useState(0)
  const [dirty, setDirty] = useState(false)
  const [retryTick, setRetryTick] = useState(0)
  const [savedAt, setSavedAt] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)
  const [saveError, setSaveError] = useState<string | null>(null)
  const [remainingMs, setRemainingMs] = useState<number | null>(null)
  const [submitError, setSubmitError] = useState<string | null>(null)

  const answersRef = useRef(answers)
  const dirtyRef = useRef(dirty)
  const dirtyKeysRef = useRef<Set<number>>(new Set())
  const dataRef = useRef(data)
  const autoSubmitArmedRef = useRef(false)

  useEffect(() => {
    answersRef.current = answers
    dirtyRef.current = dirty
    dataRef.current = data
  })

  const setDirtySafeFalse = () => {
    setDirty(false)
    dirtyRef.current = false
    dirtyKeysRef.current.clear()
  }

  const flush = useCallback(async (): Promise<boolean> => {
    const attempt = dataRef.current
    if (!attempt || attempt.status !== 'InProgress') return true
    const keys = [...dirtyKeysRef.current]
    if (keys.length === 0) {
      setDirtySafeFalse()
      return true
    }
    const sent = keys.map((qid) => [qid, answersRef.current[qid] ?? ''] as const)
    const payload = {
      answers: sent.map(([qid, value]) => ({ examQuestionId: qid, value })),
    }
    setSaving(true)
    try {
      await api(`/api/exams/attempts/${attempt.attemptId}/draft`, {
        method: 'PUT',
        body: JSON.stringify(payload),
      })
      for (const [qid, value] of sent) {
        if (answersRef.current[qid] === value) dirtyKeysRef.current.delete(qid)
      }
      if (dirtyKeysRef.current.size === 0) setDirtySafeFalse()
      setSavedAt(new Date().toLocaleTimeString('vi-VN'))
      setSaveError(null)
      return true
    } catch (err) {
      if (err instanceof ApiError && err.status === 409) {
        setDirtySafeFalse()
        setSaveError(err.serverMessage ?? 'Bài đã nộp — không thể lưu đáp án')
        return true
      }
      setSaveError(readError(err))
      return false
    } finally {
      setSaving(false)
    }
  }, [])

  useEffect(() => {
    if (!data || hydratedFor === data.attemptId) return
    const initial: Record<number, string> = {}
    for (const question of data.questions) {
      if (question.yourValue) initial[question.examQuestionId] = question.yourValue
    }
    setAnswers(initial)
    answersRef.current = initial
    setHydratedFor(data.attemptId)
  }, [data, hydratedFor])

  useEffect(() => {
    if (!dirty || !data || data.status !== 'InProgress') return
    const timer = setTimeout(() => {
      void flush().then((ok) => {
        if (!ok) setRetryTick((tick) => tick + 1)
      })
    }, 3000)
    return () => clearTimeout(timer)
  }, [dirty, answers, data, flush, retryTick])

  useEffect(() => {
    const onVisibility = () => {
      if (document.visibilityState === 'hidden' && dirtyRef.current) void flush()
    }
    document.addEventListener('visibilitychange', onVisibility)
    return () => document.removeEventListener('visibilitychange', onVisibility)
  }, [flush])

  useEffect(() => {
    const onBeforeUnload = (event: BeforeUnloadEvent) => {
      if (!dirtyRef.current) return
      event.preventDefault()
      const attempt = dataRef.current
      if (!attempt) return
      const dirtyKeys = [...dirtyKeysRef.current]
      if (dirtyKeys.length === 0) return
      void apiKeepalive(`/api/exams/attempts/${attempt.attemptId}/draft`, {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          answers: dirtyKeys.map((qid) => ({
            examQuestionId: qid,
            value: answersRef.current[qid] ?? '',
          })),
        }),
      })
    }
    window.addEventListener('beforeunload', onBeforeUnload)
    return () => window.removeEventListener('beforeunload', onBeforeUnload)
  }, [])

  const submitMutation = useMutation({
    mutationFn: async () => {
      if (dirtyRef.current) await flush()
      return api<AttemptDto>(`/api/exams/attempts/${id}/submit`, { method: 'POST' })
    },
    onSuccess: (result) => {
      queryClient.setQueryData(['exam-attempt', id], result)
      setDirtySafeFalse()
      setSubmitError(null)
    },
    onError: (err) => {
      if (!(err instanceof ApiError && err.status === 409)) setSubmitError(readError(err))
      void queryClient.invalidateQueries({ queryKey: ['exam-attempt', id] })
    },
  })

  useEffect(() => {
    if (!data || data.status !== 'InProgress') {
      setRemainingMs(null)
      return
    }
    const offset = Date.parse(data.serverTime) - Date.now()
    const compute = () =>
      Math.max(0, Date.parse(data.deadlineAt) - (Date.now() + offset))
    setRemainingMs(compute())
    const interval = setInterval(() => setRemainingMs(compute()), 500)
    return () => clearInterval(interval)
  }, [data])

  useEffect(() => {
    if (remainingMs === null || remainingMs > 0 || !data || data.status !== 'InProgress') return
    if (autoSubmitArmedRef.current) return
    autoSubmitArmedRef.current = true
    submitMutation.mutate()
  }, [remainingMs, data, submitMutation])

  if (query.isLoading) {
    return <div className="py-20 text-center text-slate-500">Đang tải đề thi…</div>
  }
  if (query.isError || !data) {
    return (
      <div className="mx-auto max-w-lg rounded-xl border border-red-200 bg-white p-8 text-center">
        <div className="text-2xl">⛔</div>
        <p className="mt-2 text-sm text-red-700">{readError(query.error)}</p>
        <Link to="/exams" className="mt-4 inline-block text-sm text-indigo-600 hover:underline">
          ← Về phòng thi
        </Link>
      </div>
    )
  }

  if (data.status === 'Submitted') {
    return <ResultView data={data} />
  }

  const question = data.questions[Math.min(current, data.questions.length - 1)]
  const answeredCount = Object.values(answers).filter((value) => value !== '').length
  const setAnswer = (examQuestionId: number, value: string) => {
    setAnswers((prev) => ({ ...prev, [examQuestionId]: value }))
    dirtyKeysRef.current.add(examQuestionId)
    setDirty(true)
    setSaveError(null)
  }
  const setTfAnswer = (examQuestionId: number, index: number, flag: string) => {
    const existing = answers[examQuestionId] ?? '----'
    const chars = existing.padEnd(4, '-').split('')
    chars[index] = flag
    setAnswer(examQuestionId, chars.join(''))
  }

  const confirmSubmit = () => {
    if (
      !window.confirm(
        `Nộp bài? Bạn đã trả lời ${answeredCount}/${data.questionCount} câu. Sau khi nộp không thể sửa đáp án.`,
      )
    )
      return
    setSubmitError(null)
    submitMutation.mutate()
  }

  const timerUrgency =
    remainingMs !== null && remainingMs <= 60_000
      ? 'text-red-600'
      : remainingMs !== null && remainingMs <= 300_000
        ? 'text-amber-600'
        : 'text-slate-800'

  return (
    <div className="-mx-4 -my-8 px-4 pb-8">
      <div className="sticky top-0 z-40 -mx-4 mb-6 border-b border-slate-200 bg-white/95 px-4 py-3 shadow-sm backdrop-blur">
        <div className="mx-auto flex max-w-4xl items-center justify-between gap-4">
          <div className="min-w-0">
            <div className="truncate font-semibold">{data.roomTitle}</div>
            <div className="text-xs text-slate-500">
              Câu {current + 1}/{data.questionCount} · đã trả lời {answeredCount}/
              {data.questionCount}
              {saveError ? (
                <span className="ml-2 text-red-600">{saveError}</span>
              ) : saving ? (
                <span className="ml-2 text-slate-400">Đang lưu…</span>
              ) : savedAt ? (
                <span className="ml-2 text-emerald-600">Đã lưu lúc {savedAt}</span>
              ) : null}
            </div>
          </div>
          <div className="flex items-center gap-3">
            <div className={`text-right font-mono text-2xl font-bold tabular-nums ${timerUrgency}`}>
              {remainingMs === null ? '--:--' : formatClock(remainingMs)}
            </div>
            <button
              onClick={confirmSubmit}
              disabled={submitMutation.isPending}
              className="rounded-md bg-indigo-600 px-4 py-2 text-sm font-medium text-white hover:bg-indigo-700 disabled:opacity-50"
            >
              {submitMutation.isPending ? 'Đang nộp…' : 'Nộp bài'}
            </button>
          </div>
        </div>
        {remainingMs !== null && remainingMs <= 300_000 && remainingMs > 0 && (
          <div className="mx-auto mt-1 max-w-4xl text-right text-xs font-medium text-amber-600">
            {remainingMs <= 60_000 ? '⚠ Còn 1 phút — nộp bài ngay!' : 'Còn dưới 5 phút'}
          </div>
        )}
        {submitError && (
          <div className="mx-auto mt-1 max-w-4xl text-right text-xs text-red-600">{submitError}</div>
        )}
      </div>

      <div className="mx-auto max-w-4xl">
        <div className="mb-4 flex gap-2">
          <button
            onClick={() => setCurrent((c) => Math.max(0, c - 1))}
            disabled={current === 0}
            className="rounded-md border border-slate-300 px-3 py-1.5 text-sm text-slate-700 hover:bg-slate-50 disabled:opacity-40"
          >
            ← Câu trước
          </button>
          <button
            onClick={() => setCurrent((c) => Math.min(data.questions.length - 1, c + 1))}
            disabled={current >= data.questions.length - 1}
            className="rounded-md border border-slate-300 px-3 py-1.5 text-sm text-slate-700 hover:bg-slate-50 disabled:opacity-40"
          >
            Câu sau →
          </button>
        </div>

        <div className="rounded-xl border border-slate-200 bg-white p-5">
          <div className="mb-3 text-xs font-semibold uppercase text-slate-400">
            Câu {current + 1}
            {question.type === 'SingleChoice' && ' · Trắc nghiệm'}
            {question.type === 'TrueFalse' && ' · Đúng/Sai'}
            {question.type === 'NumberInput' && ' · Trả lời ngắn'}
          </div>
          <div className="text-slate-800">
            <MathText text={question.statement} />
          </div>

          {question.type === 'SingleChoice' && (
            <ol className="mt-4 space-y-2">
              {question.options.map((option, index) => {
                const selected = answers[question.examQuestionId] === String(option.key)
                return (
                  <li key={option.key}>
                    <label
                      className={`flex cursor-pointer gap-3 rounded-lg border p-3 ${
                        selected
                          ? 'border-indigo-500 bg-indigo-50'
                          : 'border-slate-200 hover:bg-slate-50'
                      }`}
                    >
                      <input
                        type="radio"
                        name={`q-${question.examQuestionId}`}
                        checked={selected}
                        onChange={() => setAnswer(question.examQuestionId, String(option.key))}
                        className="mt-1 h-4 w-4 shrink-0 accent-indigo-600"
                      />
                      <span className="font-semibold text-slate-600">{LETTERS[index]}.</span>
                      <div className="min-w-0 flex-1 text-sm">
                        <MathText text={option.text} />
                      </div>
                    </label>
                  </li>
                )
              })}
            </ol>
          )}

          {question.type === 'TrueFalse' && (
            <div className="mt-4 space-y-3">
              {question.options.map((option, index) => {
                const value = answers[question.examQuestionId] ?? ''
                const chosen = value[index]
                return (
                  <div key={option.key} className="rounded-lg border border-slate-200 p-3">
                    <div className="text-sm text-slate-800">
                      <MathText text={option.text} />
                    </div>
                    <div className="mt-2 flex gap-2">
                      {[
                        { flag: '1', label: 'Đúng' },
                        { flag: '0', label: 'Sai' },
                      ].map(({ flag, label }) => (
                        <button
                          key={flag}
                          type="button"
                          onClick={() => setTfAnswer(question.examQuestionId, index, flag)}
                          className={`rounded-md border px-4 py-1.5 text-sm font-medium ${
                            chosen === flag
                              ? flag === '1'
                                ? 'border-emerald-500 bg-emerald-50 text-emerald-700'
                                : 'border-red-400 bg-red-50 text-red-600'
                              : 'border-slate-300 text-slate-600 hover:bg-slate-50'
                          }`}
                        >
                          {label}
                        </button>
                      ))}
                    </div>
                  </div>
                )
              })}
            </div>
          )}

          {question.type === 'NumberInput' && (
            <div className="mt-4">
              <input
                className="w-full max-w-md rounded-md border border-slate-300 px-3 py-2 text-sm focus:border-indigo-500 focus:outline-none focus:ring-1 focus:ring-indigo-500"
                value={answers[question.examQuestionId] ?? ''}
                onChange={(e) => setAnswer(question.examQuestionId, e.target.value)}
                placeholder="Nhập câu trả lời…"
                maxLength={50}
                autoFocus
              />
              <p className="mt-1 text-xs text-slate-400">
                Bỏ khoảng trắng và dùng dấu phẩy/thập phân tuỳ cách giáo viên yêu cầu.
              </p>
            </div>
          )}
        </div>

        <div className="mt-6 rounded-xl border border-slate-200 bg-white p-4">
          <div className="mb-2 text-xs font-semibold uppercase text-slate-400">
            Danh sách câu
          </div>
          <div className="flex flex-wrap gap-1.5 overflow-x-auto">
            {data.questions.map((q, index) => {
              const answered = Boolean(answers[q.examQuestionId])
              return (
                <button
                  key={q.examQuestionId}
                  onClick={() => setCurrent(index)}
                  className={`h-9 w-9 rounded-md text-sm font-medium ${
                    index === current
                      ? 'bg-indigo-600 text-white ring-2 ring-indigo-300'
                      : answered
                        ? 'bg-indigo-100 text-indigo-700 hover:bg-indigo-200'
                        : 'bg-slate-100 text-slate-500 hover:bg-slate-200'
                  }`}
                >
                  {index + 1}
                </button>
              )
            })}
          </div>
        </div>

        <div className="mt-6 flex justify-between gap-3">
          <button
            onClick={() => setCurrent((c) => Math.max(0, c - 1))}
            disabled={current === 0}
            className="rounded-md border border-slate-300 px-4 py-2 text-sm text-slate-700 hover:bg-slate-50 disabled:opacity-40"
          >
            ← Câu trước
          </button>
          {current >= data.questions.length - 1 ? (
            <button
              onClick={confirmSubmit}
              disabled={submitMutation.isPending}
              className="rounded-md bg-indigo-600 px-5 py-2 text-sm font-medium text-white hover:bg-indigo-700 disabled:opacity-50"
            >
              Nộp bài
            </button>
          ) : (
            <button
              onClick={() => setCurrent((c) => Math.min(data.questions.length - 1, c + 1))}
              className="rounded-md border border-slate-300 px-4 py-2 text-sm text-slate-700 hover:bg-slate-50"
            >
              Câu sau →
            </button>
          )}
        </div>
      </div>
    </div>
  )
}
