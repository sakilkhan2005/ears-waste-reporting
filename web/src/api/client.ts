import { authHeaders } from '../auth/session'
import type {
  Activity, AuditEvent, CalculationRules, Company, DocumentDto, Invoice, InvoiceSummary, Me, PeriodSummary, Snapshot, UploadResponse, WasteReport,
} from './types'

export class ApiError extends Error {
  readonly status: number
  constructor(status: number, message: string) {
    super(message)
    this.status = status
  }
}

async function request(path: string, init: RequestInit = {}): Promise<Response> {
  const response = await fetch(path, { ...init, headers: { ...(await authHeaders()), ...(init.headers ?? {}) } })
  if (!response.ok) {
    let message = `${response.status} ${response.statusText}`
    try {
      const body = await response.json()
      message = body.error ?? body.detail ?? body.title ?? message
    } catch { /* not JSON */ }
    if (response.status === 401) message = 'You are not signed in, or your sign-in has expired. Refresh the page.'
    if (response.status === 403) message = 'You do not have permission to do this.'
    if (response.status === 429) message = 'Too many uploads in a short time. Wait a minute and try again.'
    if (response.status === 404) message = 'Not found, or you do not have access to it.'
    throw new ApiError(response.status, message)
  }
  return response
}

const get = async <T,>(path: string): Promise<T> => (await request(path)).json()
const post = async <T,>(path: string, body?: unknown): Promise<T> =>
  (await request(path, {
    method: 'POST',
    headers: body === undefined ? {} : { 'Content-Type': 'application/json' },
    body: body === undefined ? undefined : JSON.stringify(body),
  })).json()

function query(params: Record<string, string | undefined | null>) {
  const q = new URLSearchParams()
  for (const [k, v] of Object.entries(params)) if (v) q.set(k, v)
  const s = q.toString()
  return s ? `?${s}` : ''
}

export const api = {
  me: () => get<Me>('/api/me'),
  companies: () => get<Company[]>('/api/companies'),

  documents: () => get<DocumentDto[]>('/api/documents'),
  upload: async (files: File[], companyCode?: string): Promise<UploadResponse> => {
    const form = new FormData()
    for (const f of files) form.append('files', f)
    if (companyCode) form.append('companyCode', companyCode)
    return (await request('/api/documents', { method: 'POST', body: form })).json()
  },
  documentFile: async (id: string) => (await request(`/api/documents/${id}/file`)).blob(),

  invoices: (status?: string, company?: string) => get<InvoiceSummary[]>(`/api/invoices${query({ status, company })}`),
  reviewQueue: () => get<InvoiceSummary[]>('/api/review-queue'),
  invoice: (id: string) => get<Invoice>(`/api/invoices/${id}`),
  activities: (id: string) => get<Activity[]>(`/api/invoices/${id}/activities`),
  audit: (id: string) => get<AuditEvent[]>(`/api/invoices/${id}/audit`),

  assignCompany: (id: string, companyCode: string, note?: string) =>
    post<InvoiceSummary>(`/api/invoices/${id}/assign-company`, { companyCode, note: note || null }),
  approve: (id: string, note?: string) => post<InvoiceSummary>(`/api/invoices/${id}/approve`, { note: note || null }),
  reject: (id: string, reason: string) => post<InvoiceSummary>(`/api/invoices/${id}/reject`, { reason }),
  recalculate: (id: string) => post<InvoiceSummary>(`/api/invoices/${id}/recalculate`),

  wasteReport: (p: { from?: string; to?: string; company?: string }) => get<WasteReport>(`/api/reports/waste${query(p)}`),
  wasteReportCsv: async (p: { from?: string; to?: string; company?: string }) =>
    (await request(`/api/reports/waste${query({ ...p, format: 'csv' })}`)).blob(),
  rules: () => get<CalculationRules>('/api/calculation-rules'),

  periods: (company?: string) => get<PeriodSummary[]>(`/api/periods${query({ company })}`),
  snapshots: (company: string, period: string) => get<Snapshot[]>(`/api/periods/${company}/${period}/snapshots`),
  closePeriod: (company: string, period: string, note?: string) => post<Snapshot>(`/api/periods/${company}/${period}/close`, { note: note || null }),
  reopenPeriod: (company: string, period: string, reason: string) => post<unknown>(`/api/periods/${company}/${period}/reopen`, { reason }),
  workbook: (company: string, period: string) => file(`/api/periods/${company}/${period}/workbook`),
  snapshotFile: (id: string) => file(`/api/snapshots/${id}/file`),
  groupWorkbook: (period: string) => file(`/api/group/${period}/workbook`),
}

/** Downloads a file with the caller's sign-in, keeping the server's file name. */
async function file(path: string): Promise<{ blob: Blob; name: string }> {
  const response = await request(path)
  const disposition = response.headers.get('Content-Disposition') ?? ''
  const name = /filename\*=UTF-8''([^;]+)/i.exec(disposition)?.[1] ?? /filename="?([^";]+)"?/i.exec(disposition)?.[1] ?? 'report.xlsx'
  return { blob: await response.blob(), name: decodeURIComponent(name) }
}
