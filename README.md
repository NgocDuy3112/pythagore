# ◆ Pythagore

Nền tảng thi & ôn tập Toán — triển khai bằng Docker Compose trên1 VPS, chạy production.

**Thành phần:** ASP.NET Core10 (API — EF Core tự chạy migration khi khởi động) · React19 +
Vite (SPA sau nginx) · PostgreSQL16 (volume `pgdata`) · Judge worker (đang phát triển).

## Triển khai

```bash
cp .env.example .env     # điền các giá trị BẮT BUỘC — xem mục Cấu hình
docker compose up --build
```

> nginx resolve IP của `api` lúc khởi động — sau khi rebuild/recreate container `api`, chạy thêm `docker compose restart web`.

| Service | URL | Ghi chú |
|---|---|---|
| Web app | http://localhost:8088 | nginx → SPA |
| API | http://localhost:8080/swagger | Swagger · `GET /health` |
| Postgres | localhost:5432 *(nội bộ compose)* | volume `pgdata` |

Migration EF và seed tài khoản chạy **tự động khi API khởi động** — không cần lệnh riêng.

## Cấu hình (`.env`)

`.env` là bản thật, **không commit**; `.env.example` chỉ là mẫu. Repo **không chứa sẵn secret
hay mật khẩu nào** — thiếu giá trị bắt buộc thì API từ chối khởi động.

| Biến | Bắt buộc | Mô tả |
|---|---|---|
| `JWT_SECRET` | ✅ | Chuỗi ngẫu nhiên ≥32 ký tự — ký access token |
| `SEED_ADMIN_PASSWORD` · `SEED_TEACHER_PASSWORD` · `SEED_STUDENT_PASSWORD` | ✅ | Mật khẩu3 tài khoản seed (≥6 ký tự, có ký tự đặc biệt) |
| `POSTGRES_PASSWORD` | ⬜ | Mặc định `pythagore_dev` — chỉ mạng nội bộ compose, không expose ra host |
| `API_PORT` · `WEB_PORT` | ⬜ | Mặc định `8080` · `8088` |
| `AUTH_SPA_BASE_URL` | ⬜ | URL SPA cho OAuth redirect (mặc định `http://localhost:8088`) |
| `GOOGLE_CLIENT_ID/SECRET` · `MICROSOFT_CLIENT_ID/SECRET` | ⬜ | Để trống = tắt nút đăng nhập tương ứng |

### Tài khoản seed

Tạo **lần đầu** khi API khởi động với database trống, theo `SEED_*_PASSWORD`:

| User | Role |
|---|---|
| `admin` | Admin |
| `teacher` | Giáo viên |
| `student` | Học sinh |

- Đổi `SEED_*` sau này **không đổi** mật khẩu đã tạo (chỉ áp dụng lúc seed đầu) — đổi mật
  khẩu bằng UI quản trị.
- Sau lần chạy đầu: HS tự đăng ký được, GV/Admin do `admin` tạo.

### Đăng nhập Google / Microsoft

1. **Google**: [console.cloud.google.com/apis/credentials](https://console.cloud.google.com/apis/credentials) → **OAuth client ID (Web application)** → Redirect URI: `https://<domain>/api/auth/callback/google`
2. **Microsoft**: [portal.azure.com](https://portal.azure.com) → App registrations (tài khoản **Personal Microsoft accounts**) → Redirect URI: `https://<domain>/api/auth/callback/microsoft`
3. Đi `GOOGLE_CLIENT_ID/SECRET`, `MICROSOFT_CLIENT_ID/SECRET` vào `.env` → `docker compose up -d api`

Luồng: OAuth → callback → email đã verify → tìm/tạo tài khoản (**mới = role Student**) → mã
1 lần → SPA `/auth-callback` → JWT. Tài khoản cùng email đã có sẵn sẽ được **link**.
**Production bắt buộc HTTPS** — provider không cho redirect `http://`.

## Vận hành

| Thao tác | Lệnh |
|---|---|
| Nâng cấp | `git pull` → `docker compose up -d --build api` → `docker compose restart web` |
| Sao lưu DB | `docker compose exec postgres pg_dump -U pythagore pythagore > backup-$(date +%F).sql` |
| Sao lưu file | volume `storage` (tài liệu, ảnh câu hỏi) — sao chép cùng `pgdata` |
| Xem log | `docker compose logs -f api` |
| Sức khoẻ | `GET /health` → `{ "status": "ok" }` |

## Phát triển

```bash
cd server && dotnet test      #168 test: unit + tích hợp
cd client && npm run build    # tsc + vite build
```

Test local (không push): UI Playwright `client/tests/` (smoke · flows · resilience) ·
`bash tests/resilience.sh` — test restart API/Postgres + worker tự nộp khi client treo
(~3 phút, cần compose đang chạy).

**Nhánh:** `main` = production (không commit trực tiếp) · `stage` = tích hợp, test xanh mới
merge sang `main` · `feature/<tên>` cắt từ `stage`.

## TODO

- [x] **Phase4.5 — Thi thử**:22 câu/90 phút cấu trúc TN THPT2025 (12+4+6, thang10),
      limit2 lần/ngày (giờ VN), dùng chung engine phòng thi — **xong**
- [x] **Phase4.5 — Trang “Tiến bộ”**: % đúng theo mảng, biểu đồ8 tuần (recharts),
      mức thành thạo — **xong**
- [ ] **Phase4.5 — Daily Challenge**:5 câu/ngày + streak + rank tuần (còn lại)
- [ ] **Phase5 — Bài code + Judge**: judge worker hoàn chỉnh (queue `SKIP LOCKED`, Docker
      sandbox,6 verdict AC/WA/TLE/MLE/RE/CE), GV tạo bài + upload zip `NN.in/NN.out`,
     2 chế độ điểm (`PercentTests` / `AllOrNothing`) — spike16/16 đã có
- [ ] **Phase6 — Production hardening**: HTTPS/TLS cho domain (bắt buộc cho OAuth),
      audit permission toàn endpoint, script backup định kỳ (`pg_dump` + `storage`),
      seed demo, UAT với giáo viên + học sinh thật
- [ ] **Stretch (cắt trước nếu thiếu thời gian)**: import CSV câu hỏi, filter nâng cao
      trong ngân hàng — xem thứ tự cắt trong `PLAN.md`

## Cấu trúc mã nguồn

```
├── docker-compose.yml      # postgres + api + web(nginx)
├── server/                 # .NET10 — modular monolith, mỗi module1 DbContext/schema
│   ├── Pythagore.Api/            # host: DI, auth JWT, migration/seed khi startup
│   ├── Pythagore.BuildingBlocks/ # contracts dùng chung (IFileStore, Policies, Roles)
│   ├── Modules/
│   │   ├── Identity/             # auth, RBAC, OAuth                          ✅
│   │   ├── Documents/            # upload, folder/tag, phân quyền, xem trước   ✅
│   │   ├── QuestionBank/         #3 kiểu câu, Domain12 mảng, KaTeX             ✅
│   │   ├── Assessment/           # phòng thi + thi thử (Kind Room|Mock)        ✅
│   │   ├── Challenge/            # thống kê tiến bộ ✅ · daily challenge ⏳
│   │   └── CodeTasks/            # bài code → queue judge                      ⏳
│   ├── Pythagore.Judge/          # worker chấm bài (Docker sandbox)            ⏳
│   └── Pythagore.Tests/          # xUnit —168 test
├── client/                 # Vite + React + TS (route guard theo role)
│   └── tests/                     # Playwright UI tests — local, không push
└── docs/ + PLAN.md         # spec chi tiết (local, gitignore)
```

---

**License:** `MITNC-1.0` (`LicenseRef-MITNC-1.0`) — điều khoản MIT cho mọi người, **trừ Excluded
Party** trong LICENSE. Source-available, không phải OSI open source — GitHub nhận diện là
license "Other".
