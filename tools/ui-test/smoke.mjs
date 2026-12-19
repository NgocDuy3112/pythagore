import { chromium } from 'playwright'

const BASE = process.env.BASE_URL || 'http://localhost:8088'

const consoleMessages = []
const pageErrors = []
const failedRequests = []
const network = []

const results = []
const check = (name, ok, detail = '') => {
  results.push({ name, ok })
  console.log(`  [${ok ? '✓' : '✗'}] ${name}${!ok && detail ? ` — ${detail}` : ''}`)
}

const browser = await chromium.launch()
const page = await browser.newPage()

page.on('console', (message) => {
  if (message.type() === 'error' || message.type() === 'warning') {
    const location = message.location()
    consoleMessages.push({ type: message.type(), text: message.text(), url: location?.url ?? '' })
  }
})
page.on('pageerror', (error) => pageErrors.push(String(error)))
page.on('requestfailed', (request) =>
  failedRequests.push({ url: request.url(), error: request.failure()?.errorText ?? 'unknown' }))
page.on('response', (response) => {
  const url = new URL(response.url())
  if (url.pathname.startsWith('/api/')) {
    network.push({ method: response.request().method(), path: url.pathname + url.search, status: response.status() })
  }
})

console.log('=== UI SMOKE QUA CHROMIUM (DevTools Protocol) ===')
console.log(`BASE: ${BASE}\n`)

console.log('--- Tải trang đăng nhập ---')
await page.goto(BASE, { waitUntil: 'networkidle' })
check('title = Pythagore', (await page.title()) === 'Pythagore')
check('có ô tên đăng nhập', await page.locator('input[autocomplete="username"]').isVisible())
check('có tab Đăng ký', await page.getByRole('button', { name: 'Đăng ký' }).isVisible())

console.log('\n--- Network lúc load (DevTools Network) ---')
for (const entry of network) console.log(`  ${entry.method} ${entry.path} → ${entry.status}`)

console.log('\n--- Đăng nhập bằng UI ---')
await page.getByRole('button', { name: 'admin (Admin)' }).click()
await page.locator('form button[type="submit"]').click()
await page.getByText('Xin chào, admin').waitFor({ timeout: 10000 })
check('demo login → dashboard hiển thị tên', true)
check('hiện role badge Admin', await page.getByText('Admin', { exact: true }).first().isVisible())

console.log('\n--- Điều hướng các trang ---')
await page.getByRole('link', { name: 'Tài liệu' }).click()
await page.getByRole('heading', { name: 'Kho tài liệu' }).waitFor({ timeout: 10000 })
check('trang Tài liệu render', true)

await page.getByRole('link', { name: 'Câu hỏi' }).click()
await page.getByRole('heading', { name: 'Ngân hàng câu hỏi' }).waitFor({ timeout: 10000 })
check('trang Câu hỏi render', true)

await page.getByRole('link', { name: 'Giáo viên' }).click()
await page.getByRole('heading', { name: 'Xin chào, admin' }).waitFor({ timeout: 10000 })
check('trang Giáo viên (role guard cho admin) render', true)

await page.getByRole('link', { name: 'Quản trị' }).click()
await page.getByRole('heading', { name: 'Quản lý tài khoản' }).waitFor({ timeout: 10000 })
check('trang Quản trị render', true)

await page.screenshot({ path: '/tmp/pythagore-ui-smoke.png', fullPage: true })
console.log('\ncreenshot: /tmp/pythagore-ui-smoke.png')

console.log('\n--- Network đầy đủ (DevTools Network) ---')
for (const entry of network) console.log(`  ${entry.method} ${entry.path} → ${entry.status}`)

const unexpectedApiErrors = network.filter(
  (entry) =>
    entry.status >= 400 &&
    !(entry.status === 401 && (entry.path.startsWith('/api/auth/me') || entry.path.startsWith('/api/auth/refresh'))),
)
check('không có API lỗi bất thường', unexpectedApiErrors.length === 0,
  unexpectedApiErrors.map((e) => `${e.method} ${e.path} → ${e.status}`).join(', '))

const isBootNoise = (message) =>
  message.text.includes('Failed to load resource') &&
  (message.url.includes('/api/auth/me') || message.url.includes('/api/auth/refresh'))

const consoleErrors = consoleMessages.filter((m) => m.type === 'error' && !isBootNoise(m))
check('không có console error bất thường', consoleErrors.length === 0,
  consoleErrors.map((m) => `${m.text} @ ${m.url}`).join(' | '))
check('không có uncaught page error', pageErrors.length === 0, pageErrors.join(' | '))
check('không có request thất bại', failedRequests.length === 0,
  failedRequests.map((f) => `${f.url} (${f.error})`).join(', '))

console.log('\n--- Console (DevTools Console) ---')
const visible = consoleMessages.filter((m) => !isBootNoise(m))
if (visible.length === 0) console.log('  (sạch — chỉ còn 2 lần401 boot đã dự kiến, đã lọc)')
for (const message of visible) console.log(`  [${message.type}] ${message.text} @ ${message.url}`)

const failed = results.filter((r) => !r.ok)
console.log(`\n${'='.repeat(50)}`)
console.log(`KẾT QUẢ UI: ${results.length - failed.length}/${results.length} đạt`)
await browser.close()
process.exit(failed.length === 0 ? 0 : 1)
