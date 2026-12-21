import { useAuth } from '../auth/AuthContext'
import { Badge } from '@/components/ui/badge'

interface ModuleCard {
  title: string
  desc: string
  phase: string
  ready: boolean
}

const MODULES: Record<string, ModuleCard[]> = {
  Admin: [
    { title: 'Quản lý tài khoản', desc: 'CRUD Admin / Giáo viên / Học sinh', phase: 'Phase 1', ready: true },
    { title: 'Kho tài liệu', desc: 'Upload, thư mục, phân quyền xem, xem trước PDF', phase: 'Phase 2', ready: true },
    { title: 'Ngân hàng câu hỏi', desc: 'Trắc nghiệm 4 phương án · Đúng/Sai 4 ý · Trả lời ngắn', phase: 'Phase 3', ready: true },
    { title: 'Phòng thi', desc: 'Đề, mật khẩu, thời gian, xáo trộn, tự nộp', phase: 'Phase 4', ready: true },
  ],
  Teacher: [
    { title: 'Kho tài liệu', desc: 'Upload, thư mục, phân quyền xem, xem trước PDF', phase: 'Phase 2', ready: true },
    { title: 'Ngân hàng câu hỏi', desc: '3 kiểu câu, Markdown + KaTeX + ảnh', phase: 'Phase 3', ready: true },
    { title: 'Phòng thi', desc: 'Tạo đề, mở/đóng, kết quả theo phòng', phase: 'Phase 4', ready: true },
    { title: 'Bài code', desc: 'Python/C++/Pascal, upload zip test, 2 chế độ điểm', phase: 'Phase 5', ready: false },
  ],
  Student: [
    { title: 'Daily Challenge', desc: '5 câu mỗi ngày, streak 🔥, rank tuần', phase: 'Phase 4.5', ready: false },
    { title: 'Thi thử', desc: '22 câu / 90 phút theo cấu trúc TN THPT 2025', phase: 'Phase 4.5', ready: false },
    { title: 'Tiến bộ', desc: '% đúng theo mảng, biểu đồ tuần, thanh thành thạo', phase: 'Phase 4.5', ready: false },
    { title: 'Bài code HSG', desc: 'Nộp bài, verdict AC/WA/TLE/MLE/RE/CE', phase: 'Phase 5', ready: false },
  ],
}

export function DashboardPage() {
  const { user } = useAuth()

  const primaryRole = user?.roles.includes('Admin')
    ? 'Admin'
    : user?.roles.includes('Teacher')
      ? 'Teacher'
      : 'Student'

  const cards = MODULES[primaryRole] ?? []

  return (
    <div>
      <div className="mb-6">
        <h1 className="text-xl font-bold">Xin chào, {user?.displayName ?? user?.userName} 👋</h1>
        <p className="mt-1 text-sm text-slate-500">
          Bạn đang đăng nhập với vai trò <strong>{user?.roles.join(' · ')}</strong> — Phase 0 hoàn tất:
          đăng nhập + phân quyền hoạt động.
        </p>
      </div>

      <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
        {cards.map((card) => (
          <div
            key={card.title}
            className={`rounded-xl border bg-white p-4 ${
              card.ready ? 'border-emerald-200' : 'border-slate-200'
            }`}
          >
            <div className="flex items-center justify-between">
              <h2 className="font-semibold">{card.title}</h2>
              <Badge className="rounded-full bg-slate-100 px-2 py-0.5 text-xs text-slate-500">
                {card.phase}
              </Badge>
            </div>
            <p className="mt-1 text-sm text-slate-500">{card.desc}</p>
            <div
              className={`mt-3 text-xs font-medium ${
                card.ready ? 'text-emerald-600' : 'text-amber-600'
              }`}
            >
              {card.ready ? '✅ Đã hoạt động' : '⏳ Sắp có'}
            </div>
          </div>
        ))}
      </div>

      <div className="mt-8 rounded-xl border border-indigo-100 bg-indigo-50 p-4 text-sm text-indigo-800">
        <strong>Đã hoạt động:</strong> đăng nhập JWT + OAuth Google/Microsoft, phân quyền 3 role, kho tài
        liệu, ngân hàng câu hỏi (KaTeX), <strong>phòng thi</strong> (vào bằng mật khẩu, autosave, timer server,
        xáo trộn theo seed, tự nộp, kết quả theo policy). Backend modular monolith + migration PostgreSQL trên compose.
      </div>
    </div>
  )
}
