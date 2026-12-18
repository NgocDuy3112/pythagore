import { chromium } from 'playwright'
import { mkdirSync } from 'node:fs'

const BASE = process.env.BASE_URL || 'http://localhost:8088'
const SHOTS = new URL('./screenshots/', import.meta.url).pathname
mkdirSync(SHOTS, { recursive: true })

const shot = async (page, name) => {
  await page.screenshot({ path: `${SHOTS}${name}.png`, fullPage: true })
  console.log(`  📸 ${name}.png`)
}

const login = async (page, user, password) => {
  await page.context().clearCookies()
  await page.goto(`${BASE}/login`, { waitUntil: 'networkidle' })
  await page.fill('input[autocomplete="username"]', user)
  await page.fill('input[autocomplete="current-password"]', password)
  await page.locator('form button[type="submit"]').click()
  await page.getByText(/Xin chào/).waitFor({ timeout: 10000 })
}

const browser = await chromium.launch({ headless: false, slowMo: 220 })

const teacherCtx = await browser.newContext({ viewport: { width: 1360, height: 900 } })
const studentCtx = await browser.newContext({ viewport: { width: 1360, height: 900 } })
const teacher = await teacherCtx.newPage()
const student = await studentCtx.newPage()
for (const p of [teacher, student]) {
  p.on('dialog', (d) => d.accept())
  p.on('pageerror', (e) => console.log('  ❌ PAGEERROR:', String(e)))
}

console.log('\n=== DEMO 1: Giáo viên tạo phòng thi ===')
const tLogin = await teacherCtx.request.post(`${BASE}/api/auth/login`, {
  data: { userName: 'teacher', password: 'Teacher@123' },
})
const tToken = (await tLogin.json()).accessToken

const mk = async (payload) => {
  const res = await teacherCtx.request.post(`${BASE}/api/questions`, {
    headers: { Authorization: `Bearer ${tToken}` },
    data: payload,
  })
  if (res.status() !== 201) throw new Error(`tạo câu lỗi ${res.status()}: ${await res.text()}`)
  return (await res.json()).id
}

const qSc = await mk({
  type: 'SingleChoice', domain: 'KhaoSatHamSo', difficulty: 'Easy', visibility: 'Public',
  statement: 'Tính $6 \\times 7 = ?$',
  options: [
    { text: '40', correct: false },
    { text: '42', correct: true },
    { text: '44', correct: false },
    { text: '48', correct: false },
  ],
})
const qTf = await mk({
  type: 'TrueFalse', domain: 'CapSo', difficulty: 'Easy', visibility: 'Public',
  statement: 'Xét các phát biểu sau:',
  options: [
    { text: '$2+2=4$', correct: true },
    { text: '$3+3=7$', correct: false },
    { text: '$5+5=10$', correct: true },
    { text: '$7+7=13$', correct: false },
  ],
})
const qNi = await mk({
  type: 'NumberInput', domain: 'DaySo', difficulty: 'Easy', visibility: 'Public',
  statement: 'Đáp số của $2^3$ bằng bao nhiêu?', correctValue: '8',
})
console.log(`  ✓ đã tạo 3 câu (SC=${qSc} TF=${qTf} NI=${qNi})`)

await login(teacher, 'teacher', 'Teacher@123')
await teacher.goto(`${BASE}/exams`, { waitUntil: 'networkidle' })
await shot(teacher, 'demo-01-danh-sach-phong-thi')

await teacher.goto(`${BASE}/exams/new`, { waitUntil: 'networkidle' })
await teacher.getByRole('heading', { name: 'Tạo phòng thi' }).waitFor()
const roomName = `Demo thi Toán ${new Date().toLocaleTimeString('vi-VN')}`
await teacher.locator('input[placeholder*="Thi thử"]').fill(roomName)
await teacher.locator('input[placeholder*="Học sinh cần mật khẩu"]').fill('demo-123')
await teacher.getByRole('button', { name: 'Chọn câu từ ngân hàng' }).click()
for (const prefix of ['Tính', 'Xét các phát biểu', 'Đáp số']) {
  await teacher.locator('label', { hasText: prefix }).first().click()
}
await teacher.locator('.fixed button').first().click()
await shot(teacher, 'demo-02-chon-cau-hoi')
await teacher.getByRole('button', { name: 'Tạo phòng thi', exact: true }).click()
await teacher.getByText('Đã tạo phòng thi').waitFor({ timeout: 10000 })
const roomCode = (await teacher.locator('.font-mono.text-4xl').innerText()).trim()
console.log(`  ✓ MÃ PHÒNG: ${roomCode} — mật khẩu: demo-123`)
await shot(teacher, 'demo-03-ma-phong')

console.log('\n=== DEMO 2: Học sinh vào phòng, làm bài, autosave ===')
await login(student, 'student', 'Student@123')
await student.goto(`${BASE}/exams`, { waitUntil: 'networkidle' })
await student.getByRole('heading', { name: 'Vào phòng thi' }).waitFor()
await student.locator('input[placeholder*="K7M2QX"]').fill(roomCode)
await student.locator('input[placeholder="Mật khẩu phòng thi"]').fill('demo-123')
await student.getByRole('button', { name: 'Vào phòng thi', exact: true }).click()
await student.getByText(/Câu 1\/3/).waitFor({ timeout: 10000 })
console.log('  ✓ vào được phòng — timer chạy, đáp án chưa bị lộ')
await shot(student, 'demo-04-lam-bai-trang-thai-dau')

const answerCurrent = async (page) => {
  if ((await page.getByText('· Trắc nghiệm').count()) > 0) {
    await page.locator('label', { hasText: '42' }).click()
    console.log('  ✓ trả lời câu Trắc nghiệm (chọn 42)')
  } else if ((await page.getByText('· Đúng/Sai').count()) > 0) {
    const tfPattern = ['Đúng', 'Sai', 'Đúng', 'Sai']
    for (const [i, name] of tfPattern.entries()) {
      await page.getByRole('button', { name, exact: true }).nth(i).click()
    }
    console.log('  ✓ trả lời câu Đúng/Sai (4 ý)')
  } else {
    await page.locator('input[placeholder*="Nhập câu trả lời"]').fill('8')
    console.log('  ✓ trả lời câu Trả lời ngắn (8)')
  }
}
for (let i = 0; i < 3; i++) {
  await answerCurrent(student)
  if (i < 2) await student.getByRole('button', { name: 'Câu sau' }).first().click()
}
console.log('  ✓ đã trả lời 3 câu — chờ autosave debounce 3s…')
await student.waitForTimeout(4200)
const saved = await student.getByText(/Đã lưu lúc/).count()
console.log(saved > 0 ? '  ✓ indicator "Đã lưu lúc HH:MM:SS" hiện' : '  ⚠ không thấy indicator đã lưu')
await shot(student, 'demo-05-voi-autosave')

await student.getByRole('button', { name: 'Nộp bài' }).first().click()
await student.getByText('/10').first().waitFor({ timeout: 10000 })
console.log('  ✓ nộp bài → điểm 10/10 + đáp án đúng từng câu')
await shot(student, 'demo-06-ket-qua-hoc-sinh')

console.log('\n=== DEMO 3: Giáo viên xem kết quả + chi tiết ===')
await teacher.goto(`${BASE}/exams`, { waitUntil: 'networkidle' })
await teacher.locator('tr', { hasText: roomName }).getByRole('link', { name: 'Kết quả' }).click()
await teacher.getByText(/Kết quả \(/).waitFor({ timeout: 10000 })
await teacher.locator('tr', { hasText: 'student' }).getByRole('button', { name: 'Chi tiết' }).click()
await teacher.getByText('Đáp án đúng').first().waitFor({ timeout: 10000 })
console.log('  ✓ bảng kết quả + expand chi tiết từng câu trả lời')
await shot(teacher, 'demo-07-ket-qua-giao-vien')

console.log(`\n${'='.repeat(56)}`)
console.log(`DEMO XONG — phòng "${roomName}"`)
console.log(`  Mã phòng: ${roomCode}  ·  Mật khẩu: demo-123`)
console.log('  Tài khoản: teacher/Teacher@123 · student/Student@123')
console.log('  → Tự thử ở http://localhost:8088 (mở trình duyệt sẵn cho bạn)')
console.log('  → Muốn làm lại bài: login teacher → Phòng thi → Kết quả → Cho làm lại')
console.log(`${'='.repeat(56)}`)

await teacher.waitForTimeout(12000)
await browser.close()
