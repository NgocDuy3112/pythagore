# ◆ Pythagore

Nền tảng thi & ôn tập Toán cho trường: đăng nhập phân quyền (Admin / Giáo viên / Học sinh),
kho tài liệu, ngân hàng câu hỏi (Markdown + KaTeX), phòng thi (autosave, chấm điểm tự động,
xáo trộn theo seed). Roadmap còn lại: Daily Challenge / Thi thử (Phase 4.5) và trình chấm
bài code Python/C++/Pascal (Phase 5).

**Stack:** ASP.NET Core 10 (modular monolith, project-per-module) · React 19 + Vite +
TypeScript + Tailwind · PostgreSQL · Judge = worker riêng + Docker sandbox.

## Chạy nhanh (Docker / Podman)

```bash
cp .env.example .env        # BẮT BUỘC điền JWT_SECRET + 3 SEED_*_PASSWORD — repo không có sẵn giá trị nào
docker compose up --build   # hoặc: podman compose up --build
```

> Lưu ý: nginx resolve IP của `api` lúc khởi động — sau khi rebuild/recreate container `api`, chạy thêm `docker compose restart web`.

| Service | URL |
|---|---|
| Web app | http://localhost:8088 |
| API (Swagger) | http://localhost:8080/swagger |
| Postgres | localhost:5432 *(nội bộ compose)* |

**Tài khoản seed** — tự tạo lần đầu theo `SEED_*_PASSWORD` trong `.env`; để trống thì API báo
lỗi khi seed (**không có mật khẩu mặc định nào trong repo**):

| User | Role |
|---|---|
| `admin` | Admin |
| `teacher` | Giáo viên |
| `student` | Học sinh |

Biến trong `.env` (bản thật, gitignore; `.env.example` là mẫu có commit): `JWT_SECRET`
(≥32 ký tự), `SEED_*_PASSWORD`, `POSTGRES_PASSWORD`, `API_PORT`, `WEB_PORT`,
`AUTH_SPA_BASE_URL`, `GOOGLE_CLIENT_ID/SECRET`, `MICROSOFT_CLIENT_ID/SECRET`.

### Đăng nhập Google / Microsoft (tài khoản cá nhân)

Để trống `GOOGLE_*` / `MICROSOFT_*` = nút đăng nhập bị tắt (mặc định). Kích hoạt:

1. **Google**: [console.cloud.google.com/apis/credentials](https://console.cloud.google.com/apis/credentials) → tạo **OAuth client ID (Web application)** → Redirect URI:
   - `http://localhost:8088/api/auth/callback/google` (compose)
   - `http://localhost:5173/api/auth/callback/google` (dev local)
2. **Microsoft**: [portal.azure.com](https://portal.azure.com) → App registrations → tạo mới với tài khoản **Personal Microsoft accounts** → Redirect URI (Web):
   - `http://localhost:8088/api/auth/callback/microsoft`
   - `http://localhost:5173/api/auth/callback/microsoft`
3. Đi `GOOGLE_CLIENT_ID/SECRET`, `MICROSOFT_CLIENT_ID/SECRET` vào `.env` → `docker compose up -d api`

Luồng: nút đăng nhập → `/api/auth/external/{provider}` → OAuth → callback → email đã verify →
tìm/tạo tài khoản (**mới = role Student**) → mã 1 lần → SPA `/auth-callback` → JWT. Tài khoản
cùng email đã có sẵn sẽ được **link** (không tạo trùng). **Prod bắt buộc HTTPS** (Phase 6) —
provider không cho redirect `http://`.

## Phát triển local

```bash
# Backend (cần Postgres local, db "pythagore")
cp server/Pythagore.Api/appsettings.Development.example.json \
   server/Pythagore.Api/appsettings.Development.json   # JWT secret + mật khẩu seed local (gitignore)
cd server && dotnet run --project Pythagore.Api        # → http://localhost:5238

# Frontend (tách process, proxy /api sang backend)
cd client && npm install && npm run dev                # → http://localhost:5173
```

> `appsettings.Development.json` chứa JWT secret + seed local (`Admin@123`…) — **chỉ environment
> Development đọc file này**, Production không đọc. Fresh clone chưa có → làm bước `cp` ở trên.

## Test

```bash
cd server && dotnet test      # 168 test: unit + tích hợp (auth, tài liệu, câu hỏi, phòng thi)
cd client && npm run build    # tsc + vite build
```

UI tests (Playwright — smoke13 + flow30 check) nằm ở `client/tests/` — **local, gitignore, không push**.

## Nhánh

Gitflow nhẹ (dev 1 người):

- `main` — **prod**: luôn chạy được, **không commit trực tiếp** — chỉ nhận merge từ `stage` khi đã test xanh
- `stage` — staging: tích hợp + test (`dotnet test`, compose) trước khi lên prod
- `feature/<tên>` — cắt từ `stage` → merge lại `stage` khi xong → test OK rồi mới `stage` → `main` (+ tag)

```bash
git checkout -b feature/<tên> stage            # bắt đầu feature
git checkout stage && git merge feature/<tên>  # xong → tích hợp
git checkout main && git merge stage           # lên prod
git tag <tên-phase>                            # đánh mốc
```

## Kiến trúc

- **Modular monolith, project-per-module** — mỗi module 1 project + 1 DbContext/schema riêng
  (cùng 1 database); giao tiếp cross-module qua interface public (vd. `IQuestionReader` —
  Assessment đọc ngân hàng khi dựng đề, không đụng DbContext khác).
- **Auth:** ASP.NET Core Identity + JWT access ngắn hạn + refresh token httponly cookie;
  role `Admin`/`Teacher`/`Student` — **server luôn là nơi quyết định phân quyền**, client chỉ
  là lớp tiện lợi (route guard).
- **API:** REST + RFC7807 ProblemDetails · **File:** abstraction `IFileStore` → local disk.

```
├── docker-compose.yml      # postgres + api + web(nginx)
├── server/                 # .NET 10 — modular monolith
│   ├── Pythagore.Api/            # host: DI, auth JWT, migration/seed khi startup
│   ├── Pythagore.BuildingBlocks/ # contracts dùng chung (IFileStore, Policies, Roles)
│   ├── Modules/
│   │   ├── Identity/             # auth, user/role, refresh token, OAuth        (Phase 0–1 ✅)
│   │   ├── Documents/            # upload, folder/tag, phân quyền, xem trước   (Phase 2 ✅)
│   │   ├── QuestionBank/         # 3 kiểu câu, Domain 12 mảng, KaTeX           (Phase 3 ✅)
│   │   ├── Assessment/           # phòng thi: snapshot đề, autosave, chấm       (Phase 4 ✅)
│   │   ├── Challenge/            # daily challenge, streak, thi thử             (Phase 4.5 ⬜)
│   │   └── CodeTasks/            # bài code + submission → queue judge          (Phase 5 ⬜)
│   ├── Pythagore.Judge/          # worker chấm bài (Docker sandbox — Phase 5 ⬜)
│   └── Pythagore.Tests/          # xUnit — 168 test
├── client/                 # Vite + React + TS — auth, route guard theo role
│   └── tests/                     # Playwright UI tests (local, không push)
└── docs/ + PLAN.md         # spec luật thi/ngân hàng/gamification/judge (local, gitignore)
```

## Trạng thái

- ✅ **Phase 0** — scaffold, compose, JWT + refresh cookie, 3 role, seed admin
- ✅ **Phase 1** — quản lý tài khoản (tạo/sửa/đổi mật khẩu/khoá, luật self-lock & last-admin),
  policy RBAC (`AdminOnly`/`TeacherOrAdmin`), spike judge 16/16 verdict
- ✅ **Phase 2** — kho tài liệu: upload (50MB, allowlist), folder/tag, phân quyền Public/Owner,
  xem trước PDF/ảnh qua blob, storage volume trên compose
- ✅ **Phase 3** — ngân hàng câu hỏi: 3 kiểu (Trắc nghiệm 4 phương án · Đúng/Sai 4 ý · Trả lời
  ngắn), Domain 12 mảng, Markdown+KaTeX+ảnh, redaction học sinh, folder, bulk xoá
- ✅ **Phase 4** — phòng thi:
  - tạo phòng: mã + mật khẩu (PBKDF2), **snapshot đề** đóng băng qua `IQuestionReader`,
    đề luôn xếp Trắc nghiệm → Đúng/Sai → Trả lời ngắn
  - vào phòng: theo window `opensAt/closesAt` + rate limit 5 lần/phút
  - làm bài: autosave debounce 3s (patch — tab không đè nhau), timer server là chuẩn,
    xáo trộn seed `hash(roomId+userId)` (câu + phương án; ý Đúng/Sai cố định)
  - chấm: 0,25 / phi tuyến 4 ý / 0,5 → thang 10; tự nộp (job 30s + khi đọc quá deadline)
  - kết quả: policy Immediate/AfterClose/Never, GV reset + bảng xếp hạng chi tiết từng câu
- ⬜ **Phase 4.5–6** — Daily Challenge/Thi thử, bài code + judge, tổng thể & deploy:
  xem `PLAN.md` và `docs/*.md` *(local, không commit)*
