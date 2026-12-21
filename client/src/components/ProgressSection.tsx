import { useQuery } from '@tanstack/react-query'
import {
  Bar,
  BarChart,
  CartesianGrid,
  Cell,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from 'recharts'
import { api, ApiError } from '../lib/api'

interface DomainStat {
  domain: string
  total: number
  correct: number
  percent: number
  mastery: 'Mastered' | 'Progressing' | 'Practice'
}

interface WeekStat {
  weekStart: string
  total: number
  correct: number
}

interface StatsResponse {
  overall: { total: number; correct: number; percent: number }
  domains: DomainStat[]
  weekly: WeekStat[]
}

const DOMAIN_LABEL: Record<string, string> = {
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

const MASTERY_LABEL: Record<DomainStat['mastery'], string> = {
  Mastered: '⭐ Thành thạo',
  Progressing: 'Đang tiến',
  Practice: 'Cần luyện',
}

const MASTERY_BAR: Record<DomainStat['mastery'], string> = {
  Mastered: 'bg-emerald-500',
  Progressing: 'bg-amber-400',
  Practice: 'bg-rose-400',
}

const MASTERY_BADGE: Record<DomainStat['mastery'], string> = {
  Mastered: 'bg-emerald-100 text-emerald-700',
  Progressing: 'bg-amber-100 text-amber-700',
  Practice: 'bg-rose-100 text-rose-600',
}

const BAR_COLOR: Record<DomainStat['mastery'], string> = {
  Mastered: '#10b981',
  Progressing: '#fbbf24',
  Practice: '#fb7185',
}

function readError(err: unknown): string {
  if (err instanceof ApiError) return err.serverMessage ?? `Lỗi ${err.status}`
  return 'Không kết nối được máy chủ'
}

export function ProgressSection() {
  const query = useQuery({
    queryKey: ['me-stats'],
    queryFn: () => api<StatsResponse>('/api/me/stats'),
  })

  if (query.isLoading) {
    return <div className="py-20 text-center text-slate-500">Đang tải thống kê…</div>
  }
  if (query.isError || !query.data) {
    return (
      <div className="rounded-xl border border-red-200 bg-white p-6 text-sm text-red-600">
        {readError(query.error)}
      </div>
    )
  }

  const { overall, domains, weekly } = query.data

  if (overall.total === 0) {
    return (
      <div>
        <h2 className="text-lg font-semibold">Tiến bộ</h2>
        <div className="mt-4 rounded-xl border border-dashed border-slate-300 bg-white p-10 text-center text-slate-500">
          Chưa có dữ liệu — làm bài phòng thi hoặc thi thử để tích luỹ số liệu.
        </div>
      </div>
    )
  }

  const domainChart = domains.map((d) => ({
    name: DOMAIN_LABEL[d.domain] ?? d.domain,
    percent: d.percent,
    label: `${d.correct}/${d.total}`,
    mastery: d.mastery,
  }))

  const weekChart = weekly.map((w) => ({
    week: w.weekStart.slice(5),
    correct: w.correct,
    total: w.total,
  }))

  return (
    <div>
      <h2 className="text-lg font-semibold">Tiến bộ</h2>
      <p className="mt-1 text-sm text-slate-500">
        Chỉ tính lần đầu trả lời mỗi câu — làm lại không làm % thay đổi.
      </p>

      <div className="mt-6 grid gap-4 sm:grid-cols-3">
        <div className="rounded-xl border border-slate-200 bg-white p-5">
          <div className="text-sm text-slate-500">Tổng câu đã làm</div>
          <div className="mt-1 text-3xl font-bold text-slate-800">{overall.total}</div>
        </div>
        <div className="rounded-xl border border-slate-200 bg-white p-5">
          <div className="text-sm text-slate-500">Câu đúng</div>
          <div className="mt-1 text-3xl font-bold text-emerald-600">{overall.correct}</div>
        </div>
        <div className="rounded-xl border border-slate-200 bg-white p-5">
          <div className="text-sm text-slate-500">Tỷ lệ đúng</div>
          <div className="mt-1 text-3xl font-bold text-indigo-600">{overall.percent}%</div>
        </div>
      </div>

      <div className="mt-6 rounded-xl border border-slate-200 bg-white p-5">
        <h2 className="font-semibold">% đúng theo mảng</h2>
        <div className="mt-4 h-72">
          <ResponsiveContainer width="100%" height="100%">
            <BarChart data={domainChart} layout="vertical" margin={{ left: 8, right: 16 }}>
              <CartesianGrid strokeDasharray="3 3" horizontal={false} />
              <XAxis type="number" domain={[0, 100]} unit="%" tick={{ fontSize: 12 }} />
              <YAxis type="category" dataKey="name" width={150} tick={{ fontSize: 11 }} />
              <Tooltip
                formatter={(value, _name, item) => [
                  `${value}% (${item.payload.label})`,
                  'Đúng',
                ]}
              />
              <Bar dataKey="percent" radius={[0, 4, 4, 0]}>
                {domainChart.map((d) => (
                  <Cell key={d.name} fill={BAR_COLOR[d.mastery]} />
                ))}
              </Bar>
            </BarChart>
          </ResponsiveContainer>
        </div>
      </div>

      <div className="mt-6 rounded-xl border border-slate-200 bg-white p-5">
        <h2 className="font-semibold">Câu đúng theo tuần (8 tuần gần nhất)</h2>
        <div className="mt-4 h-64">
          <ResponsiveContainer width="100%" height="100%">
            <BarChart data={weekChart} margin={{ left: -20, right: 8 }}>
              <CartesianGrid strokeDasharray="3 3" />
              <XAxis dataKey="week" tick={{ fontSize: 11 }} />
              <YAxis allowDecimals={false} tick={{ fontSize: 12 }} />
              <Tooltip />
              <Bar dataKey="correct" name="Đúng" fill="#6366f1" radius={[4, 4, 0, 0]} />
            </BarChart>
          </ResponsiveContainer>
        </div>
      </div>

      <div className="mt-6 rounded-xl border border-slate-200 bg-white p-5">
        <h2 className="font-semibold">Mức thành thạo theo mảng</h2>
        <div className="mt-4 space-y-3">
          {domains.map((d) => (
            <div key={d.domain}>
              <div className="flex items-center justify-between text-sm">
                <span className="text-slate-700">{DOMAIN_LABEL[d.domain] ?? d.domain}</span>
                <span className="flex items-center gap-2 text-slate-500">
                  <span className={`rounded-full px-2 py-0.5 text-xs font-medium ${MASTERY_BADGE[d.mastery]}`}>
                    {MASTERY_LABEL[d.mastery]}
                  </span>
                  {d.correct}/{d.total}
                </span>
              </div>
              <div className="mt-1 h-2 rounded-full bg-slate-100">
                <div
                  className={`h-2 rounded-full ${MASTERY_BAR[d.mastery]}`}
                  style={{ width: `${d.percent}%` }}
                />
              </div>
            </div>
          ))}
        </div>
      </div>
    </div>
  )
}
