// Shapes returned by the EARS API (src/Ears.Api/Endpoints). Dates are ISO strings; DateOnly is "yyyy-MM-dd".

export type InvoiceStatus = 'Ready' | 'NeedsReview' | 'Approved' | 'Rejected'
export type DocumentStatus = 'Queued' | 'Processing' | 'Extracted' | 'Failed'

export interface Me {
  user: string
  allCompanies: boolean
  companies: string[]
  canUpload: boolean
  canReview: boolean
  canApproveReports: boolean
}

export interface Company { code: string; legalName: string; abn?: string | null }

export interface DocumentDto {
  id: string
  fileName: string
  companyCode: string | null
  status: DocumentStatus
  uploadedBy: string
  uploadedAt: string
  sizeBytes: number
  error: string | null
  invoiceId: string | null
  jobStatus: string | null
  attempts: number | null
}

export interface UploadResponse {
  accepted: { documentId: string; jobId: string | null; fileName: string; duplicate: boolean }[]
  rejected: { fileName: string; error: string }[]
}

export interface InvoiceSummary {
  id: string
  documentId: string
  companyCode: string | null
  status: InvoiceStatus
  vendorName: string | null
  invoiceNumber: string | null
  invoiceDate: string | null
  subtotalExGst: number | null
  totalIncGst: number | null
  lineCount: number
  tier: string
  adapterKey: string | null
  reviewReasons: string[]
  extractedAt: string
}

export interface InvoiceLine {
  id: string
  lineNo: number
  page: number | null
  serviceDate: string | null
  itemCode: string | null
  description: string | null
  customerRef: string | null
  salesOrder: string | null
  quantity: number | null
  uom: string | null
  binSize: string | null
  weightKg: number | null
  unitPrice: number | null
  amountExGst: number | null
  gst: number | null
  amountIncGst: number | null
  lineType: string
}

export interface Invoice {
  id: string
  documentId: string
  companyCode: string | null
  companyMatchMethod: string
  companyMatchReason: string | null
  status: InvoiceStatus
  engine: string
  tier: string
  adapterKey: string | null
  vendorName: string | null
  vendorAbn: string | null
  vendorAccountNumber: string | null
  billToName: string | null
  billToAbn: string | null
  siteAddress: string | null
  invoiceNumber: string | null
  invoiceDate: string | null
  dueDate: string | null
  poNumber: string | null
  currency: string
  subtotalExGst: number | null
  gst: number | null
  totalIncGst: number | null
  pageCount: number | null
  reviewReasons: string[]
  issues: string[]
  extractedAt: string
  reviewedBy: string | null
  reviewedAt: string | null
  reviewNote: string | null
  lines: InvoiceLine[]
}

export interface Activity {
  id: string
  lineNo: number
  lineDescription: string | null
  period: string
  serviceDate: string | null
  wasteStreamId: string | null
  wasteStream: string | null
  treatment: string | null
  quantityKg: number | null
  method: string
  isEstimate: boolean
  basis: string
  rulesVersion: string
  problem: string | null
}

export interface AuditEvent {
  id: number
  at: string
  user: string
  action: string
  entityType: string
  entityId: string
  companyCode: string | null
  details: string | null
}

export interface WasteReportRow {
  companyCode: string | null
  period: string
  wasteStreamId: string | null
  wasteStream: string | null
  treatment: string | null
  quantityKg: number
  estimatedKg: number
  activities: number
  invoices: number
  uncalculatedActivities: number
}

export interface WasteReport {
  rulesVersion: string
  rulesDraft: boolean
  from: string | null
  to: string | null
  company: string | null
  unit: string
  totalKg: number
  rows: WasteReportRow[]
  pendingReviewKg: number
  pendingReviewInvoices: number
  uncalculatedActivities: number
}

export interface CalculationRules {
  version: string
  status: string | null
  approvedBy: string | null
  effectiveFrom: string | null
  reportingUnit: string
  binWeights: { binSize: string; kgPerBin: number; aliases: string[]; note: string | null }[]
  wasteStreams: { id: string; name: string; treatment: string; match: string[]; vendors: string[]; note: string | null }[]
  excludedLines: { rule: string; name: string; match: string[]; lineTypes: string[] }[]
}

export interface PeriodSummary {
  companyCode: string
  period: string
  status: 'Open' | 'Closed' | 'Reopened'
  version: number
  invoicesApproved: number
  invoicesReady: number
  invoicesNeedsReview: number
  invoicesRejected: number
  approvedKg: number
  pendingKg: number
  closedBy: string | null
  closedAt: string | null
  reopenReason: string | null
  blockers: number
}

export interface Snapshot {
  id: string
  companyCode: string
  period: string
  version: number
  fileName: string
  sha256: string
  sizeBytes: number
  totalKg: number
  activityCount: number
  invoiceCount: number
  rulesVersion: string
  rulesDraft: boolean
  createdBy: string
  createdAt: string
  note: string | null
}
