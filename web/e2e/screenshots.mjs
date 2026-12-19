// Browser walk-through of the screens on the 7 test invoices, saving a screenshot of each step.
// Needs: the API running in Development (dotnet run --project src/Ears.Api) with an empty database,
// the screens built (npm run build), and Chrome or Edge installed.
// Run: npm run screenshots   (EARS_URL and CHROME_PATH can be set)
import { chromium } from 'playwright-core'
import { existsSync, mkdirSync, readdirSync } from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'

const here = path.dirname(fileURLToPath(import.meta.url))
const base = process.env.EARS_URL ?? 'http://localhost:5102'
const out = path.join(here, 'screenshots')
const invoices = path.resolve(here, '../../samples/invoices')
mkdirSync(out, { recursive: true })

const chromePaths = [
  process.env.CHROME_PATH,
  '/usr/bin/google-chrome',
  'C:/Program Files/Google/Chrome/Application/chrome.exe',
  'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe',
].filter(Boolean)
const executablePath = chromePaths.find(p => existsSync(p))
if (!executablePath) throw new Error('Chrome/Edge not found: set CHROME_PATH')

const browser = await chromium.launch({ executablePath, args: ['--no-sandbox'] })
const page = await browser.newPage({ viewport: { width: 1500, height: 950 } })
const problems = []
page.on('console', m => m.type() === 'error' && problems.push(`console: ${m.text()}`))
page.on('response', r => r.status() >= 400 && problems.push(`HTTP ${r.status()} ${r.url()}`))
page.on('pageerror', e => problems.push(`page error: ${e.message}`))
const shot = async name => { await page.screenshot({ path: path.join(out, `${name}.png`), fullPage: false }); console.log('saved', name) }
const check = (ok, what) => { if (!ok) problems.push(`FAILED: ${what}`); console.log(ok ? 'ok  ' : 'FAIL', what) }

// 1. upload all 7 as the central reviewer
await page.goto(`${base}/upload`)
const pdfs = readdirSync(invoices).filter(f => f.endsWith('.pdf')).map(f => path.join(invoices, f))
await page.setInputFiles('input[type=file]', pdfs)
await shot('01-upload-chosen')
await page.getByRole('button', { name: /^Upload 7 files/ }).click()
await page.getByRole('status').waitFor()
await page.waitForFunction(() => document.querySelectorAll('tbody .badge-extracted').length === 7, null, { timeout: 60000 })
await shot('02-upload-extracted')

// 2. invoices list and review queue
await page.getByRole('link', { name: 'Invoices', exact: true }).click()
await page.locator('tbody tr').nth(6).waitFor()
check(await page.locator('tbody tr').count() === 7, '7 invoices listed')
await shot('03-invoices')
await page.getByRole('link', { name: /Review queue/ }).click()
await page.getByText('Riverbend Waste').waitFor()
await shot('04-review-queue')

// 3. Riverbend: assign CONTOSO, approve with a note
await page.getByRole('link', { name: 'Riverbend Waste' }).click()
await page.getByText('Needs a person because').waitFor()
await page.waitForTimeout(800)
await shot('05-riverbend-review')
await page.getByLabel('Assign company').selectOption('CONTOSO')
await page.getByRole('button', { name: 'Assign company' }).click()
await page.locator('.head-facts').getByText('Contoso').waitFor()
check(await page.getByRole('button', { name: 'Approve' }).isDisabled(), 'approve needs a note while kg reasons are open')
await page.getByPlaceholder(/Bin weight confirmed/).fill('SIZE1 bin weight to be confirmed with Riverbend')
await page.getByRole('button', { name: 'Approve' }).click()
await page.locator('.head-facts .badge-approved').waitFor()
await page.getByRole('tab', { name: 'Audit trail' }).click()
await page.getByRole('cell', { name: 'Approved' }).waitFor()
await shot('06-riverbend-approved-audit')

// 4. NorthgateMedical: PDF next to lines and kg
await page.goto(`${base}/?company=CONTOSO`)
await page.getByRole('link', { name: /Northgate Medical/ }).click()
await page.getByRole('tab', { name: /Lines and kg/ }).waitFor()
await page.waitForTimeout(1500)
check((await page.locator('.head-facts').innerText()).includes('31,482.6 kg'), 'NorthgateMedical shows 31,482.6 kg')
await shot('07-northgateMedical-lines-kg')
await page.getByRole('tab', { name: 'Invoice details' }).click()
await shot('08-northgateMedical-details')

// 5. BPR: bin estimates
await page.goto(`${base}/`)
await page.getByRole('link', { name: /Bayside Paper Recovery/ }).click()
await page.getByText('Bins × kg per bin').first().waitFor()
await page.getByRole('button', { name: 'Hide PDF' }).click()
await shot('09-bpr-bin-estimates')

// 6. report and rules
await page.goto(`${base}/report`)
await page.getByText('DRAFT rules').waitFor()
const total = await page.locator('tfoot').innerText()
check(total.includes('182,045.6 kg'), `report total 182,045.6 kg (got ${total.replace(/\s+/g, ' ')})`)
await shot('10-report-all')
const download = page.waitForEvent('download')
await page.getByRole('button', { name: 'Download CSV' }).click()
check((await download).suggestedFilename().endsWith('.csv'), 'CSV downloads')
await page.goto(`${base}/rules`)
await page.getByRole('heading', { name: 'Bin weights' }).waitFor()
await shot('11-rules')

// 7. monthly close: approve Summit (April 2025), close the month, look at versions, reopen
await page.goto(`${base}/close?company=CONTOSO`)
const april = () => page.locator('tbody tr', { hasText: 'Apr 2025' }).first()
await april().waitFor()
check(await april().getByRole('button', { name: 'Close month' }).isDisabled(), 'cannot close April while Summit is not approved')
await shot('12-close-blocked')
await page.goto(`${base}/`)
await page.getByRole('link', { name: /Summit/ }).click()
await page.getByRole('button', { name: 'Approve' }).click()
await page.locator('.head-facts .badge-approved').waitFor()
await page.goto(`${base}/close?company=CONTOSO`)
await april().getByRole('button', { name: 'Close month' }).click()
await page.getByPlaceholder(/Signed off/).fill('April signed off')
await page.getByRole('button', { name: 'Confirm close' }).click()
await april().getByText('Closed v1').waitFor()
await page.getByText('EARS_CONTOSO_2025-04_v1.xlsx').waitFor()
await shot('13-closed-v1-versions')
const xlsx = page.waitForEvent('download')
await page.getByRole('button', { name: 'EARS_CONTOSO_2025-04_v1.xlsx' }).click()
check((await xlsx).suggestedFilename() === 'EARS_CONTOSO_2025-04_v1.xlsx', 'v1 workbook downloads')
const draft = page.waitForEvent('download')
await page.locator('tbody tr', { hasText: 'Jan 2026' }).first().getByRole('button', { name: 'Download draft' }).click()
check((await draft).suggestedFilename() === 'EARS_CONTOSO_2026-01_DRAFT.xlsx', 'draft workbook downloads')
await april().getByRole('button', { name: 'Reopen…' }).click()
await page.getByRole('button', { name: 'Confirm reopen' }).waitFor()
check(await page.getByRole('button', { name: 'Confirm reopen' }).isDisabled(), 'reopen needs a reason')
await page.getByPlaceholder(/Late invoice/).fill('Correction from Summit')
await page.getByRole('button', { name: 'Confirm reopen' }).click()
await april().getByText('Reopened v1').waitFor()
await shot('14-reopened')

// 8. a CONTOSO-only user sees only CONTOSO
await page.getByLabel('Signed in as').selectOption('contoso.reviewer@ears.local')
await page.goto(`${base}/report`)
await page.getByText('Contoso total').waitFor()
check(!(await page.getByText('Northwind total').count()), 'CONTOSO user sees no NORTHWIND kg')
await shot('15-report-contoso-user')
await page.goto(`${base}/`)
await page.locator('tbody tr').first().waitFor()
check(await page.locator('tbody tr').count() === 4, 'CONTOSO user sees 4 invoices (3 + Riverbend)')
await page.getByLabel('Signed in as').selectOption('fabrikam.viewer@ears.local')
await page.waitForTimeout(800)
check(!(await page.getByRole('link', { name: 'Upload' }).count()), 'FABRIKAM viewer has no Upload menu')
await shot('16-fabrikam-viewer')

await browser.close()
if (problems.length) { console.error(problems.join('\n')); process.exit(1) }
console.log('All checks passed. Screenshots in', out)
