# 2. Architecture

## The big picture

```mermaid
flowchart TB
  subgraph Browser
    SPA[React screens<br/>MSAL sign-in]
  end
  subgraph AppService[Azure App Service - one process]
    API[ASP.NET Core minimal API]
    W[Background worker]
  end
  SPA -- Bearer token --> API
  API --> SQL[(Azure SQL<br/>row-level security)]
  W --> SQL
  API --> BLOB[(Blob Storage<br/>original PDFs, issued reports)]
  W --> BLOB
  W --> CU[Content Understanding]
  W --> DI[Document Intelligence]
  API -. telemetry .-> AI[Application Insights]
  Entra[Microsoft Entra ID] -. tokens, app roles .-> SPA
```

It is a **modular monolith**: one deployable app containing the API, the background worker and the built screens.
Inside, the code is split into layers that only depend inwards:

```mermaid
flowchart LR
  Api[Ears.Api<br/>HTTP, auth, worker] --> Infra[Ears.Infrastructure<br/>EF Core, Azure, Excel]
  Api --> App[Ears.Application<br/>adapters, rules, calculator]
  Infra --> App
  App --> Domain[Ears.Domain<br/>entities]
  Infra --> Domain
```

- **Domain** has no dependencies. It holds the entities and the `StandardInvoice` model.
- **Application** is pure C#: no database, no HTTP, no Azure. Vendor adapters, line classification, company
  resolution, validation and the kg calculator live here, which makes them fast and easy to unit-test.
- **Infrastructure** talks to the outside world: EF Core and migrations, the AI engines, Blob Storage, the job
  queue, Excel generation and monthly close.
- **Api** wires everything up: endpoints, sign-in, rate limiting, security headers, the worker, and static files.

## Design decisions (and why)

| Decision | Chosen | Why | Alternative you could try |
|---|---|---|---|
| App shape | Modular monolith | One small team, one deploy, transactions across modules are simple | Split the worker into an Azure Function or Container App when volume grows |
| Extraction | Content Understanding `prebuilt-invoice`, then Document Intelligence | CU returned all 163 lines of the longest invoice; DI's invoice model returned 68. Both give markdown with tables, which adapters can read | Custom-trained DI models per vendor |
| Vendor differences | Small adapter class per layout + generic fallback | Layouts are stable and few; code is testable and explicit; unknown vendors still work (and go to review) | Configuration-driven mapping, or an LLM prompt per vendor |
| Background work | SQL table as the job queue | No extra service; the job and the invoice save in one transaction; retries with back-off; several workers are safe (optimistic concurrency stamp) | Azure Service Bus or Storage Queues |
| Calculation | Typed C# rules + a versioned JSON rules file | Business can change bin weights without a code change; every kg records the rules version | Rules in the database with an admin screen and approval |
| Multi-company | App roles + EF Core query filters **and** SQL row-level security | Defence in depth: even a bug or hand-written SQL can't read another company | Separate databases per company |
| Reporting | Excel workbook, issued once per month, write-once | What the Business already uses; immutable for audit | Power BI on top of the same tables |
| Documents | Original PDF stored by SHA-256 | Exact duplicates detected for free; evidence never changes | – |
| Dev experience | SQLite + local folder + replay engine + dev sign-in | Runs on any PC in minutes with no Azure | Docker Compose with SQL Server |

## Data model

```mermaid
erDiagram
  SourceDocument ||--o{ ProcessingJob : "extracted by"
  SourceDocument ||--o| InvoiceRecord : produces
  InvoiceRecord ||--|{ InvoiceLineRecord : has
  InvoiceLineRecord ||--o| EnvironmentalActivity : "becomes (service lines only)"
  ReportingPeriod ||--o{ ReportSnapshot : "issued versions"
  ReportSnapshot ||--o{ EnvironmentalActivity : "included"
  InvoiceRecord ||--o{ AuditEvent : history
```

| Table | What it holds |
|---|---|
| `Documents` | Uploaded file: name, SHA-256, blob path, who uploaded it, company if chosen |
| `Jobs` | Extraction jobs: status, attempts, next try, lock, last error |
| `Invoices` / `InvoiceLines` | The StandardInvoice as extracted: header, lines (with page numbers), review reasons, status |
| `Activities` | One kg figure per service line: stream, treatment, method (W001–W003), estimate flag, factor, rules version, basis text |
| `Periods` / `Snapshots` | Each company's months (Open / Closed / Reopened, version) and every issued workbook with its SHA-256 |
| `AuditEvents` | Who did what and when (upload, extraction, assignment, approval, close, reopen) |
| `Companies` / `VendorAccounts` | Loaded from `config/companies.json` |

The extracted values and the calculated values are kept separately, so you can always see what the PDF said, what was
calculated, and with which rules.

## Processing pipeline in code

| Step | Class |
|---|---|
| Upload, SHA-256, duplicate file check, queue job | `Infrastructure/Jobs/DocumentIntakeService` |
| Claim job, retry with back-off | `Infrastructure/Jobs/JobQueue`, `Api/Worker/JobWorker` |
| Run engines in order until one works | `Infrastructure/Engines/EngineChain` |
| Pick adapter, build StandardInvoice | `Application/Processing/InvoiceProcessor`, `Application/Adapters/*` |
| Classify lines, read quantities and bin sizes | `Application/Extraction/LineRules` |
| Decide the company | `Application/Companies/CompanyResolver` |
| Check totals and arithmetic | `Application/Validation/InvoiceValidator` |
| Duplicate invoice check, save | `Infrastructure/Jobs/DocumentProcessor` |
| kg per line | `Application/Calculation/WasteCalculator`, `Infrastructure/Jobs/CalculationService` |
| Review, approve, reject | `Infrastructure/Jobs/ReviewService` |
| Workbook, close, reopen | `Infrastructure/Reporting/MonthlyWorkbook`, `MonthlyReportService` |

## Environments

| | Development (your PC) | Azure |
|---|---|---|
| Sign-in | Dev users, switchable in the screen | Microsoft Entra ID (MSAL, PKCE), app roles |
| Database | SQLite file `data/ears-dev.db`, created automatically | Azure SQL, Entra-only, migrations applied by deploy |
| Files | `data/documents` folder | Blob Storage via managed identity |
| Extraction | Azure AI if you set endpoints, otherwise replay of saved output | Azure AI via managed identity (no keys) |
| Close with draft rules | Allowed | Blocked in prod |

Next: [3. Run it locally](03-run-locally.md)
