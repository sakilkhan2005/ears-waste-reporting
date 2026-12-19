# 9. API reference

All endpoints are under `/api` and need a signed-in user unless marked anonymous. In Development, send
`X-Dev-User` / `X-Dev-Roles` headers instead of a token. Errors use Problem Details (`application/problem+json`).

## Documents and invoices

| Endpoint | Role | What |
|---|---|---|
| `POST /api/documents` | Invoice.Upload | Multipart field `files` (PDF, up to 25 MB each) and optional `companyCode`. The same file twice returns the existing document. Rate-limited |
| `GET /api/documents`, `/api/documents/{id}`, `/api/documents/{id}/file` | signed in | Upload status, job status, attempts and error; download the original |
| `GET /api/invoices?status=&company=` | signed in | Invoices you may see (Ready, NeedsReview, Approved, Rejected) |
| `GET /api/invoices/{id}`, `/api/invoices/{id}/audit` | signed in | Header, lines, review reasons, validation issues; audit trail |
| `GET /api/review-queue` | Invoice.Review | Invoices that need a person |
| `POST /api/invoices/{id}/assign-company` | Invoice.Review | `{ "companyCode": "CONTOSO", "note": "..." }` |
| `POST /api/invoices/{id}/approve` | Invoice.Review | `{ "note": "..." }`, needs a company; the note is required while review reasons are open |
| `POST /api/invoices/{id}/reject` | Invoice.Review | `{ "reason": "..." }` (required) |

## kg and reports

| Endpoint | Role | What |
|---|---|---|
| `GET /api/invoices/{id}/activities` | signed in | Each service line in kg: stream, treatment, method, estimate or not, basis |
| `POST /api/invoices/{id}/recalculate` | Invoice.Review | Recalculate with the current rules (not for Approved or Rejected invoices, or closed months) |
| `GET /api/reports/waste?from=2025-01&to=2025-06&company=CONTOSO&format=csv` | signed in | kg by company, month, stream and treatment (your companies only) |
| `GET /api/calculation-rules` | signed in | The rules in use, with version and approval status |
| `GET /api/companies` | signed in | Companies you may see |

## Monthly close

| Endpoint | Role | What |
|---|---|---|
| `GET /api/periods?company=` | signed in | Each company's months: status, version, approved and waiting invoices, kg |
| `GET /api/periods/{company}/{yyyy-MM}/workbook` | signed in | Closed month: the issued file. Open month: a DRAFT built from what is approved now |
| `POST /api/periods/{company}/{yyyy-MM}/close` | Report.Approve | `{ "note": "..." }`. Refused while any invoice in the month is Ready or NeedsReview |
| `POST /api/periods/{company}/{yyyy-MM}/reopen` | Report.Approve | `{ "reason": "..." }` (required). The issued version stays on record |
| `GET /api/periods/{company}/{yyyy-MM}/snapshots`, `GET /api/snapshots/{id}/file` | signed in | Issued versions; the file is checked against its SHA-256 before it's returned |
| `GET /api/group/{yyyy-MM}/workbook` | Company.All | All companies together |

The workbook has 7 sheets: Monthly Summary, Branch Summary, Vendor Summary, Invoice Details, Calculation Details,
Exceptions, Audit References.

## Other

| Endpoint | Role | What |
|---|---|---|
| `GET /api/me` | signed in | Your name, companies and permissions |
| `GET /api/auth-config` | anonymous | Tells the screens which sign-in to use (Development or Entra ID, client ID, authority, scope) |
| `GET /health` | anonymous | The process is up |
| `GET /health/ready` | anonymous | The database is reachable (used by App Service health check) |

Next: [10. How it was built](10-how-it-was-built.md)
