import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Fragment, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { MathText } from '../components/MathText'
import { api, ApiError } from '../lib/api'
import type { ExamRoomDto } from './ExamsPage'

interface TeacherResultRow {
  attemptId: number
  studentName: string
  status: string
  score: number | null
  correctCount: number
  questionCount: number
  autoSubmitted: boolean
  startedAt: string
  submittedAt: string | null
}

interface ExamResultsDto {
  room: ExamRoomDto
  attempts: TeacherResultRow[]
}

interface AttemptDetail {
  attemptId: number
  status: string
  score: number | null
  resultVisible: boolean
  questions: {
    examQuestionId: number
    type: string
    statement: string
    options: { key: number; text: string }[]
    yourValue: string | null
    isCorrect: boolean | null
    points: number | null
    correctText: string | null
    correctFlags: string | null
  }[]
}

const POLICY_LABEL: Record<string, string> = {
  Immediate: 'Hiện điểm ngay sau nộp',
  AfterClose: 'Hiện điểm sau khi đóng phòng',
  Never: 'Không hiện điểm cho học sinh',
}

function readError(err: unknown): string {
  if (err instanceof ApiError) return err.serverMessage ?? `Lỗi ${err.status}`
  return 'Không kết nối được máy chủ'
}

function answerText(question: AttemptDetail['questions'][number], value: string | null): string {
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

function correctText(question: AttemptDetail['questions'][number]): string {
  if (question.type === 'TrueFalse' && question.correctFlags) {
    return question.correctFlags
      .split('')
      .map((c, i) => `ý ${i + 1}: ${c === '1' ? 'Đúng' : 'Sai'}`)
      .join(' · ')
  }
  return question.correctText ?? '—'
}

function AttemptDetailPanel({ attemptId }: { attemptId: number }) {
  const query = useQuery({
    queryKey: ['exam-attempt-detail', attemptId],
    queryFn: () => api<AttemptDetail>(`/api/exams/attempts/${attemptId}`),
    staleTime: 60_000,
  })

  if (query.isLoading) return <div className="py-4 text-sm text-slate-500">Đang tải chi tiết…</div>
  if (query.isError || !query.data) {
    return <div className="py-4 text-sm text-red-600">{readError(query.error)}</div>
  }

  const detail = query.data

  return (
    <div className="space-y-3">
      {detail.questions.map((question, index) => (
        <div
          key={question.examQuestionId}
          className={`rounded-lg border p-3 ${
            question.isCorrect ? 'border-emerald-200 bg-emerald-50/40' : 'border-red-200 bg-red-50/30'
          }`}
        >
          <div className="flex items-start justify-between gap-2">
            <span className="text-xs font-semibold text-slate-500">Câu {index + 1}</span>
            <span
              className={`rounded-full px-2 py-0.5 text-xs font-medium ${
                question.isCorrect ? 'bg-emerald-100 text-emerald-700' : 'bg-red-100 text-red-700'
              }`}
            >
              {question.isCorrect ? '✓' : '✗'} {question.points ?? 0} điểm
            </span>
          </div>
          <div className="mt-1 text-sm text-slate-800">
            <MathText text={question.statement} />
          </div>
          <div className="mt-2 space-y-0.5 text-sm">
            <div>
              <span className="text-slate-500">HS trả lời: </span>
              <span className={question.isCorrect ? 'text-emerald-700' : 'text-red-600'}>
                {answerText(question, question.yourValue)}
              </span>
            </div>
            <div>
              <span className="text-slate-500">Đáp án đúng: </span>
              <span className="font-medium">{correctText(question)}</span>
            </div>
          </div>
        </div>
      ))}
    </div>
  )
}

export function ExamResultsPage() {
  const { id } = useParams()
  const queryClient = useQueryClient()
  const [expanded, setExpanded] = useState<number | null>(null)

  const query = useQuery({
    queryKey: ['exam-results', id],
    queryFn: () => api<ExamResultsDto>(`/api/exams/${id}/results`),
  })

  const closeMutation = useMutation({
    mutationFn: () => api(`/api/exams/${id}/close`, { method: 'POST' }),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: ['exam-results', id] }),
  })

  const resetMutation = useMutation({
    mutationFn: (attemptId: number) =>
      api(`/api/exams/${id}/attempts/${attemptId}/reset`, { method: 'POST' }),
    onSuccess: () => {
      setExpanded(null)
      void queryClient.invalidateQueries({ queryKey: ['exam-results', id] })
    },
  })

  if (query.isLoading) return <div className="py-20 text-center text-slate-500">Đang tải…</div>
  if (query.isError || !query.data) {
    return (
      <div className="mx-auto max-w-lg rounded-xl border border-red-200 bg-white p-8 text-center">
        <p className="text-sm text-red-700">{readError(query.error)}</p>
        <Link to="/exams" className="mt-4 inline-block text-sm text-indigo-600 hover:underline">
          ← Về phòng thi
        </Link>
      </div>
    )
  }

  const { room, attempts } = query.data
  const submitted = attempts.filter((a) => a.status === 'Submitted')

  const confirmClose = () => {
    if (window.confirm('Đóng phòng ngay? Mọi bài làm dở dang sẽ được tự nộp.')) {
      closeMutation.mutate()
    }
  }

  return (
    <div className="mx-auto max-w-4xl">
      <Link to="/exams" className="text-sm text-slate-500 hover:text-slate-700">
        ← Phòng thi
      </Link>

      <div className="mt-2 rounded-xl border border-slate-200 bg-white p-5">
        <div className="flex flex-wrap items-start justify-between gap-4">
          <div>
            <h1 className="text-xl font-bold">{room.title}</h1>
            <div className="mt-1 text-sm text-slate-500">
              Mã phòng{' '}
              <span className="rounded bg-indigo-50 px-1.5 py-0.5 font-mono font-semibold tracking-widest text-indigo-700">
                {room.code}
              </span>{' '}
              · {room.questionCount} câu · {room.durationMinutes} phút ·{' '}
              {POLICY_LABEL[room.showResultPolicy]}
            </div>
            <div className="mt-1 text-sm text-slate-500">
              Mở: {new Date(room.opensAt).toLocaleString('vi-VN')} →{' '}
              {new Date(room.closesAt).toLocaleString('vi-VN')}
            </div>
          </div>
          <div className="flex items-center gap-2">
            <span
              className={`rounded-full px-2.5 py-1 text-xs font-medium ${
                room.status === 'Open'
                  ? 'bg-emerald-100 text-emerald-700'
                  : room.status === 'Upcoming'
                    ? 'bg-amber-100 text-amber-700'
                    : 'bg-slate-100 text-slate-500'
              }`}
            >
              {room.status === 'Open'
                ? 'Đang mở'
                : room.status === 'Upcoming'
                  ? 'Sắp mở'
                  : 'Đã đóng'}
            </span>
            {room.status !== 'Closed' && (
              <button
                onClick={confirmClose}
                disabled={closeMutation.isPending}
                className="rounded-md border border-red-200 px-3 py-1.5 text-sm text-red-600 hover:bg-red-50 disabled:opacity-50"
              >
                Đóng phòng ngay
              </button>
            )}
          </div>
        </div>
      </div>

      <div className="mt-6">
        <h2 className="mb-3 font-semibold">
          Kết quả ({submitted.length}/{attempts.length} đã nộp)
        </h2>

        {attempts.length === 0 ? (
          <div className="rounded-xl border border-dashed border-slate-300 bg-white p-8 text-center text-sm text-slate-500">
            Chưa có học sinh nào vào phòng.
          </div>
        ) : (
          <div className="overflow-x-auto rounded-xl border border-slate-200 bg-white">
            <table className="w-full min-w-[700px] text-sm">
              <thead>
                <tr className="bg-slate-50 text-left text-xs font-semibold uppercase text-slate-500">
                  <th className="px-4 py-3">#</th>
                  <th className="px-4 py-3">Học sinh</th>
                  <th className="px-4 py-3">Trạng thái</th>
                  <th className="px-4 py-3 text-right">Điểm</th>
                  <th className="px-4 py-3 text-right">Câu đúng</th>
                  <th className="px-4 py-3">Nộp lúc</th>
                  <th className="px-4 py-3 text-right">Thao tác</th>
                </tr>
              </thead>
              <tbody>
                {attempts.map((attempt) => (
                  <Fragment key={attempt.attemptId}>
                    <tr className="border-t border-slate-100 hover:bg-slate-50/60">
                      <td className="px-4 py-3 text-slate-400">
                        {attempt.status === 'Submitted'
                          ? submitted.findIndex((s) => s.attemptId === attempt.attemptId) + 1
                          : '—'}
                      </td>
                      <td className="px-4 py-3 font-medium">{attempt.studentName}</td>
                      <td className="px-4 py-3">
                        <span
                          className={`rounded-full px-2 py-0.5 text-xs font-medium ${
                            attempt.status === 'Submitted'
                              ? 'bg-emerald-100 text-emerald-700'
                              : 'bg-amber-100 text-amber-700'
                          }`}
                        >
                          {attempt.status === 'Submitted'
                            ? attempt.autoSubmitted
                              ? 'Tự nộp'
                              : 'Đã nộp'
                            : 'Dở dang'}
                        </span>
                      </td>
                      <td className="px-4 py-3 text-right font-semibold">
                        {attempt.status === 'Submitted' ? (attempt.score ?? 0) : '—'}
                      </td>
                      <td className="px-4 py-3 text-right text-slate-600">
                        {attempt.status === 'Submitted'
                          ? `${attempt.correctCount}/${attempt.questionCount}`
                          : '—'}
                      </td>
                      <td className="px-4 py-3 text-slate-500">
                        {attempt.submittedAt
                          ? new Date(attempt.submittedAt).toLocaleTimeString('vi-VN')
                          : '—'}
                      </td>
                      <td className="px-4 py-3 text-right">
                        <div className="flex justify-end gap-2">
                          <button
                            onClick={() =>
                              setExpanded(expanded === attempt.attemptId ? null : attempt.attemptId)
                            }
                            className="rounded-md border border-slate-200 px-2.5 py-1 text-xs text-slate-700 hover:bg-slate-100"
                          >
                            {expanded === attempt.attemptId ? 'Ẩn' : 'Chi tiết'}
                          </button>
                          <button
                            onClick={() => {
                              if (
                                window.confirm(
                                  `Cho ${attempt.studentName} làm lại? Bài làm hiện tại sẽ bị xoá.`,
                                )
                              )
                                resetMutation.mutate(attempt.attemptId)
                            }}
                            disabled={resetMutation.isPending}
                            className="rounded-md border border-slate-200 px-2.5 py-1 text-xs text-red-600 hover:bg-red-50 disabled:opacity-50"
                          >
                            Cho làm lại
                          </button>
                        </div>
                      </td>
                    </tr>
                    {expanded === attempt.attemptId && (
                      <tr>
                        <td colSpan={7} className="bg-slate-50/60 px-4 py-4">
                          <AttemptDetailPanel attemptId={attempt.attemptId} />
                        </td>
                      </tr>
                    )}
                  </Fragment>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </div>
  )
}
