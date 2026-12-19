const kgFormat = new Intl.NumberFormat('en-AU', { maximumFractionDigits: 1 })
const moneyFormat = new Intl.NumberFormat('en-AU', { style: 'currency', currency: 'AUD' })
const numberFormat = new Intl.NumberFormat('en-AU', { maximumFractionDigits: 3 })

export const kg = (v: number | null | undefined) => (v === null || v === undefined ? '–' : `${kgFormat.format(v)} kg`)
export const money = (v: number | null | undefined) => (v === null || v === undefined ? '–' : moneyFormat.format(v))
export const num = (v: number | null | undefined) => (v === null || v === undefined ? '' : numberFormat.format(v))

/** "2025-04-30" → "30/04/2025" (Australian order), without time-zone shifts. */
export function date(v: string | null | undefined) {
  if (!v) return '–'
  const [y, m, d] = v.slice(0, 10).split('-')
  return `${d}/${m}/${y}`
}

export function dateTime(v: string | null | undefined) {
  if (!v) return '–'
  return new Date(v).toLocaleString('en-AU', { dateStyle: 'short', timeStyle: 'short' })
}

/** "2025-04" → "Apr 2025" */
export function month(v: string) {
  const [y, m] = v.split('-').map(Number)
  if (!y || !m) return v
  return new Date(Date.UTC(y, m - 1, 1)).toLocaleString('en-AU', { month: 'short', year: 'numeric', timeZone: 'UTC' })
}

export const statusLabel: Record<string, string> = {
  Ready: 'Ready', NeedsReview: 'Needs review', Approved: 'Approved', Rejected: 'Rejected',
  Queued: 'Queued', Processing: 'Processing', Extracted: 'Extracted', Failed: 'Failed',
}

export const methodLabel: Record<string, string> = {
  W001: 'Weighed kg', W002: 'Bins × kg per bin', W003: 'Tonnes × 1,000', EX001: 'Levy – excluded', EX002: 'Charge – excluded',
}

export function bytes(n: number) {
  return n > 1024 * 1024 ? `${(n / 1024 / 1024).toFixed(1)} MB` : `${Math.max(1, Math.round(n / 1024))} KB`
}

export function downloadBlob(blob: Blob, name: string) {
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = url
  a.download = name
  a.click()
  setTimeout(() => URL.revokeObjectURL(url), 1000)
}

export function companyName(code: string | null | undefined) {
  if (!code) return 'Not decided'
  return ({ NORTHWIND: 'Northwind', CONTOSO: 'Contoso', FABRIKAM: 'Fabrikam' } as Record<string, string>)[code] ?? code
}
