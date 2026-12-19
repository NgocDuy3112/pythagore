import { chromium } from 'playwright'
import { mkdirSync } from 'node:fs'

const BASE = process.env.BASE_URL || 'http://localhost:8088'
const SHOTS = new URL('./screenshots/', import.meta.url).pathname
mkdirSync(SHOTS, { recursive: true })

const results = []
const consoleMessages = []
const pageErrors = []
const network = []

const check = (name, ok, detail = '') => {
  results.push({ name, ok })
  console.log(`  [${ok ? '✓' : '✗'}] ${name}${!ok && detail ? ` — ${detail}` : ''}`)
}

const isBootNoise = (message) =>
  message.text.includes('Failed to load resource') &&
  (message.url.includes('/api/auth/me') ||
    message.url.includes('/api/auth/refresh') ||
    message.url.includes('/api/auth/login'))

const browser = await chromium.launch()
const page = await browser.newPage()
page.on('dialog', (dialog) => dialog.accept())
page.on('console', (message) => {
  if (message.type() === 'error' || message.type() === 'warning') {
    const location = message.location()
    consoleMessages.push({ type: message.type(), text: message.text(), url: location?.url ?? '' })
  }
})
page.on('pageerror', (error) => pageErrors.push(String(error)))
page.on('response', (response) => {
  const url = new URL(response.url())
  if (url.pathname.startsWith('/api/')) {
    network.push({ method: response.request().method(), path: url.pathname, status: response.status() })
  }
})

const shot = async (name) => {
  await page.screenshot({ path: `${SHOTS}${name}.png`, fullPage: true })
}

const login = async (user, password) => {
  await page.context().clearCookies()
  await page.goto(`${BASE}/login`, { waitUntil: 'networkidle' })
  await page.fill('input[autocomplete="username"]', user)
  await page.fill('input[autocomplete="current-password"]', password)
  await page.locator('form button[type="submit"]').click()
  await page.getByText(/Xin chào/).waitFor({ timeout: 10000 })
}

console.log('=== UI FLOW CHI TIẾT (Playwright) ===\n')

console.log('---1. Đăng nhập sai → thông báo lỗi ---')
await page.goto(`${BASE}/login`, { waitUntil: 'networkidle' })
await page.fill('input[autocomplete="username"]', 'admin')
await page.fill('input[autocomplete="current-password"]', 'sai-het')
await page.locator('form button[type="submit"]').click()
await page.getByText('Sai tên đăng nhập hoặc mật khẩu').waitFor({ timeout: 5000 })
check('hiển thị lỗi sai mật khẩu', true)
await shot('01-sai-mat-khau')

console.log('\n---2. Đăng ký qua UI (tab Đăng ký) ---')
const regEmail = `ui${Date.now()}@test.local`
await page.getByRole('button', { name: 'Đăng ký' }).click()
await page.locator('input[type="email"]').fill(regEmail)
await page.locator('input[placeholder="Tên hiển thị"], input').nth(1).fill('HS UI Test')
await page.locator('input[type="password"]').fill('Sv@12345')
await page.locator('form button[type="submit"]').click()
await page.getByText(/Xin chào/).waitFor({ timeout: 10000 })
check('đăng ký → vào dashboard tự động', (await page.content()).includes('HS UI Test') || (await page.content()).includes(regEmail.split('@')[0]))
await shot('02-dashboard-sau-dang-ky')

console.log('\n---3. Học sinh: nav thiếu trang admin + guard ---')
const navText = await page.locator('header nav').innerText()
check('nav KHÔNG có Quản trị', !navText.includes('Quản trị'))
await page.goto(`${BASE}/admin`, { waitUntil: 'networkidle' })
await page.waitForTimeout(500)
check('vào /admin bị redirect về trang chủ', new URL(page.url()).pathname === '/', page.url())

console.log('\n---4. Học sinh: trang câu hỏi read-only ---')
await page.goto(`${BASE}/questions`, { waitUntil: 'networkidle' })
await page.getByRole('heading', { name: 'Ngân hàng câu hỏi' }).waitFor()
check('KHÔNG có nút Tạo câu hỏi', (await page.getByRole('button', { name: '+ Tạo câu hỏi' }).count()) === 0)
await shot('03-hoc-sinh-cau-hoi')

console.log('\n---5. Giáo viên: tạo câu hỏi qua editor ---')
await login('teacher', 'Teacher@123')
await page.goto(`${BASE}/questions`, { waitUntil: 'networkidle' })
const uniqueStatement = `Câu tạo từ UI ${Date.now()} — tính $1+2+\\ldots+n$`
await page.getByRole('button', { name: '+ Tạo câu hỏi' }).click()
await page.locator('textarea[placeholder*="Markdown"]').fill(uniqueStatement)
const optionInputs = page.locator('input[placeholder^="Phương án"]')
await optionInputs.nth(0).fill('UI đáp án A')
await optionInputs.nth(1).fill('UI đáp án B')
await optionInputs.nth(2).fill('UI đáp án C')
await optionInputs.nth(3).fill('UI đáp án D')
await page.locator('input[name="correct-option"]').first().check()
check('preview panel hiển thị nội dung', (await page.locator('.math-text').first().innerText()).includes('1+2'))
await shot('04-editor-cau-hoi')
await page.getByRole('button', { name: 'Lưu câu hỏi' }).click()
await page.getByText('Câu tạo từ UI').first().waitFor({ timeout: 10000 })
check('lưu → câu xuất hiện trong danh sách', true)

console.log('\n---6. Xem câu (modal) ---')
await page.getByText('Câu tạo từ UI').first().click()
await page.getByText('Xem trước', { exact: false }).count()
await page.locator('.math-text').first().waitFor()
check('modal xem câu mở + render KaTeX', true)
await shot('05-xem-cau')
await page.locator('button:has-text("✕")').first().click()

console.log('\n---7. Xoá câu vừa tạo ---')
const row = page.locator('tr', { hasText: 'Câu tạo từ UI' })
await row.getByRole('button', { name: 'Xoá' }).click()
await page.waitForTimeout(800)
check('xoá → câu biến mất', (await page.getByText('Câu tạo từ UI').count()) === 0)

console.log('\n---8. Tải tài liệu qua modal ---')
await page.goto(`${BASE}/documents`, { waitUntil: 'networkidle' })
const docName = `tai-lieu-ui-${Date.now()}.pdf`
await page.getByRole('button', { name: '↑ Tải lên' }).click()
await page.locator('input[type="file"]').setInputFiles({
  name: docName,
  mimeType: 'application/pdf',
  buffer: Buffer.from('%PDF-1.4 ui-test'),
})
await page.getByRole('button', { name: 'Tải lên', exact: true }).click()
await page.getByText(docName).first().waitFor({ timeout: 10000 })
check('upload → thẻ tài liệu xuất hiện', true)
await shot('06-tai-lieu')

console.log('\n---9. Xem trước PDF (iframe blob) ---')
await page.getByRole('button', { name: 'Xem' }).first().click()
await page.locator('iframe').waitFor({ timeout: 10000 })
check('modal xem trước mở iframe', true)
await shot('07-xem-truoc-pdf')
await page.getByRole('button', { name: 'Đóng ✕' }).click()

console.log('\n---10. Xoá tài liệu ---')
const docCard = page.locator('div', { hasText: docName }).last()
await page.getByRole('button', { name: 'Xoá' }).first().click()
await page.waitForTimeout(800)
check('xoá → thẻ biến mất', (await page.getByText(docName).count()) === 0)

console.log('\n---11. Admin: tạo tài khoản qua form ---')
await login('admin', 'Admin@123')
await page.goto(`${BASE}/admin`, { waitUntil: 'networkidle' })
const newUserName = `uiadm${Date.now()}`
await page.getByRole('button', { name: '+ Tạo tài khoản' }).click()
await page.locator('input[minlength="3"]').fill(newUserName)
await page.locator('input[type="password"]').fill('Abc@12345')
await page.locator('form button[type="submit"]:has-text("Tạo tài khoản")').click()
await page.getByText(newUserName).first().waitFor({ timeout: 10000 })
check('tạo user → dòng xuất hiện', true)
await shot('08-quan-tri-tai-khoan')

const api = await page.request
const loginResp = await api.post(`${BASE}/api/auth/login`, {
  data: { userName: 'admin', password: 'Admin@123' },
})
const adminToken = (await loginResp.json()).accessToken
const usersResp = await api.get(`${BASE}/api/users?q=${newUserName}`, {
  headers: { Authorization: `Bearer ${adminToken}` },
})
const created = (await usersResp.json()).items.find((u) => u.userName === newUserName)
if (created) {
  await api.post(`${BASE}/api/users/${created.id}/lock`, {
    headers: { Authorization: `Bearer ${adminToken}` },
    data: { locked: true },
  })
}
check('dọn user test (khoá)', Boolean(created))

console.log('\n---12. Giáo viên: tạo phòng thi qua UI ---')
await login('teacher', 'Teacher@123')
const examApi = page.request
const examLogin = await examApi.post(`${BASE}/api/auth/login`, {
  data: { userName: 'teacher', password: 'Teacher@123' },
})
const examToken = (await examLogin.json()).accessToken
const examTs = Date.now()
const examStatement = `Câu đề thi UI ${examTs} — $\\sqrt{4}$ = ?`
const examQuestion = await examApi.post(`${BASE}/api/questions`, {
  headers: { Authorization: `Bearer ${examToken}` },
  data: {
    type: 'SingleChoice',
    domain: 'KhaoSatHamSo',
    statement: examStatement,
    difficulty: 'Easy',
    visibility: 'Public',
    options: [
      { text: 'UI-P-Đúng', correct: true },
      { text: 'UI-P-Sai1', correct: false },
      { text: 'UI-P-Sai2', correct: false },
      { text: 'UI-P-Sai3', correct: false },
    ],
  },
})
check('chuẩn bị câu cho đề thi', examQuestion.status() === 201)
const examQuestionId = (await examQuestion.json()).id

await page.goto(`${BASE}/exams/new`, { waitUntil: 'networkidle' })
await page.getByRole('heading', { name: 'Tạo phòng thi' }).waitFor()
const roomName = `Phòng UI ${Date.now()}`
await page.locator('input[placeholder*="Thi thử"]').fill(roomName)
await page.locator('input[placeholder*="Học sinh cần mật khẩu"]').fill('mat-khau-ui')
await page.getByRole('button', { name: 'Chọn câu từ ngân hàng' }).click()
await page.locator('label', { hasText: `Câu đề thi UI ${examTs}` }).click()
await page.locator('.fixed button').first().click()
await page.getByRole('button', { name: 'Tạo phòng thi', exact: true }).click()
await page.getByText('Đã tạo phòng thi').waitFor({ timeout: 10000 })
check('tạo phòng → màn mã phòng', true)
const roomCode = (await page.locator('.font-mono.text-4xl').innerText()).trim()
check('mã phòng 6 ký tự', /^[A-Z0-9]{6}$/.test(roomCode), roomCode)
await shot('09-tao-phong-thi')
await page.getByRole('link', { name: 'Về danh sách' }).click()
await page.getByText(roomName).first().waitFor()
check('phòng xuất hiện trong danh sách', true)
await shot('10-danh-sach-phong-thi')

console.log('\n---13. Học sinh: vào phòng → làm bài → nộp ---')
await login('student', 'Student@123')
await page.goto(`${BASE}/exams`, { waitUntil: 'networkidle' })
await page.getByRole('heading', { name: 'Vào phòng thi' }).waitFor()
await page.locator('input[placeholder*="K7M2QX"]').fill(roomCode)
await page.locator('input[placeholder="Mật khẩu phòng thi"]').fill('mat-khau-ui')
await page.getByRole('button', { name: 'Vào phòng thi', exact: true }).click()
await page.getByText(/Câu 1\/1/).waitFor({ timeout: 10000 })
check('màn làm bài + timer hiện', (await page.locator('text=/\\d{2}:\\d{2}/').count()) > 0)
await page.locator('label', { hasText: 'UI-P-Đúng' }).click()
await shot('11-lam-bai')
await page.getByRole('button', { name: 'Nộp bài' }).first().click()
await page.getByText('/10').first().waitFor({ timeout: 10000 })
check('nộp bài → thấy điểm x/10', true)
await shot('12-ket-qua-thi')

console.log('\n---14. Giáo viên: xem kết quả phòng ---')
await login('teacher', 'Teacher@123')
await page.goto(`${BASE}/exams`, { waitUntil: 'networkidle' })
await page.locator('tr', { hasText: roomName }).getByRole('link', { name: 'Kết quả' }).click()
await page.getByText(/Kết quả \(/).waitFor({ timeout: 10000 })
check('trang kết quả render', true)
check('thấy bài đã nộp trong bảng', (await page.getByText('Đã nộp').count()) > 0)
await shot('13-ket-qua-gv')

const examCleanup = await examApi.post(`${BASE}/api/questions/bulk`, {
  headers: { Authorization: `Bearer ${examToken}` },
  data: { ids: [examQuestionId], delete: true },
})
check('dọn câu đề thi', examCleanup.status() === 204)

console.log('\n---15. Đăng xuất ---')
await page.getByRole('button', { name: 'Đăng xuất' }).click()
await page.waitForURL('**/login', { timeout: 10000 })
check('đăng xuất → về trang login', true)

const unexpectedApiErrors = network.filter(
  (entry) =>
    entry.status >= 400 &&
    !(entry.status === 401 &&
      (entry.path.startsWith('/api/auth/me') ||
        entry.path.startsWith('/api/auth/refresh') ||
        entry.path.startsWith('/api/auth/login'))),
)
check('không có API lỗi bất thường', unexpectedApiErrors.length === 0,
  unexpectedApiErrors.map((e) => `${e.method} ${e.path} → ${e.status}`).join(', '))

const consoleErrors = consoleMessages.filter((m) => m.type === 'error' && !isBootNoise(m))
check('không có console error bất thường', consoleErrors.length === 0,
  consoleErrors.map((m) => `${m.text} @ ${m.url}`).join(' | '))
check('không có page error', pageErrors.length === 0, pageErrors.join(' | '))

console.log('\n--- Console ---')
const visible = consoleMessages.filter((m) => !isBootNoise(m))
if (visible.length === 0) console.log('  (sạch)')
for (const message of visible) console.log(`  [${message.type}] ${message.text} @ ${message.url}`)

const failed = results.filter((r) => !r.ok)
console.log(`\n${'='.repeat(50)}`)
console.log(`UI FLOW: ${results.length - failed.length}/${results.length} đạt — screenshots: ${SHOTS}`)
await browser.close()
process.exit(failed.length === 0 ? 0 : 1)
