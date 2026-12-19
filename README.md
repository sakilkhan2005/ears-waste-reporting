# EARS – Environmental Activity Reporting System

Turn waste-collection invoices (PDF) into **kilograms of waste per company, per month**, with a human review step,
an audit trail, and a monthly Excel report that is locked once it is issued.

This is a complete, working learning project: a .NET 10 API with a background worker, a React screen set, Azure AI
document extraction, SQL Server row-level security, infrastructure as code (Bicep), CI/CD, and a step-by-step Azure
deployment guide. It runs fully offline on your PC, with no Azure account needed, using saved extraction results.

> **All data in this repository is fictional.** The companies (Northwind, Contoso, Fabrikam), vendors, people,
> addresses, phone numbers, ABNs and account numbers are made up. The sample invoices in `samples/invoices` are
> generated test documents marked TEST SAMPLE, not real tax invoices.

```mermaid
flowchart LR
  A[PDF invoice] --> B[Upload<br/>SHA-256, Blob]
  B --> C[Job queue]
  C --> D[Extract<br/>Content Understanding]
  D --> E[Vendor adapter<br/>StandardInvoice]
  E --> F[Company + validation]
  F --> G[kg per line<br/>rules file]
  G --> H{Sure?}
  H -- yes --> I[Ready]
  H -- no --> J[Review queue]
  J --> I
  I --> K[Approve]
  K --> L[Monthly Excel<br/>close = immutable v1]
```

## What it does

1. **Upload** PDF invoices from different waste vendors (each vendor has its own layout).
2. **Extract** the header, every service line and the totals with Azure AI **Content Understanding**
   (falls back to **Document Intelligence**; offline it replays saved results).
3. **Normalise** every vendor into one `StandardInvoice` shape with a small **vendor adapter** per layout.
4. **Work out the company** (Northwind, Contoso, Fabrikam) from the vendor account number, ABN or name. If unsure, it asks a person.
5. **Validate**: lines add up to the subtotal, subtotal + GST = total, duplicates are caught.
6. **Calculate kg** for every line with a versioned rules file: weighed kg, tonnes × 1000, or bins × kg per bin.
   Fuel levies, washing and other charges are excluded.
7. **Review**: anything uncertain goes to a review queue, where a person sees the PDF next to the extracted lines.
8. **Report and close the month**: a 7-sheet Excel workbook from approved data only. Closing a month stores an
   immutable copy with its SHA-256; reopening creates version 2 and keeps version 1.

![Review screen](docs/images/05-riverbend-review.png)

## Quick start (offline, about 5 minutes)

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download) and [Node.js 20+](https://nodejs.org).

```bash
git clone https://github.com/<you>/<this-repo>.git
cd <this-repo>
dotnet test                       # 161 tests, no Azure needed

cd web && npm install && npm run build && cd ..
dotnet run --project src/Ears.Api # open http://localhost:5102
```

On Windows PowerShell, use `npm.cmd` instead of `npm` if scripts are blocked.

Upload the 7 PDFs from `samples/invoices`. Six become **Ready** and one (Riverbend) goes to the **Review queue**,
because its customer and bin weight are unclear. The full walk-through is in [docs/03-run-locally.md](docs/03-run-locally.md).

## Documentation

Read these in order if you're learning:

| # | Guide | What you learn |
|---|---|---|
| 1 | [What it does](docs/01-what-it-does.md) | The business problem, the invoice journey, the screens |
| 2 | [Architecture](docs/02-architecture.md) | Modular monolith, layers, data model, every design decision and why |
| 3 | [Run it locally](docs/03-run-locally.md) | Run, test, use the screens, switch test users, optional Azure AI |
| 4 | [Deploy to Azure](docs/04-deploy-to-azure.md) | Entra ID, Bicep, SQL, managed identity, publish: every command, plus known problems and fixes |
| 5 | [Calculation rules](docs/05-calculation-rules.md) | How kg is calculated, the rules file, what is never guessed |
| 6 | [Extraction and vendor adapters](docs/06-extraction-and-adapters.md) | Engines, adapters, line classification, **tutorial: add a vendor** |
| 7 | [Testing](docs/07-testing.md) | Unit, integration, SQL Server, browser tests; ground truth |
| 8 | [Security](docs/08-security.md) | Sign-in, roles, row-level security, least privilege, headers |
| 9 | [API reference](docs/09-api-reference.md) | Every endpoint and who may call it |
| 10 | [How it was built](docs/10-how-it-was-built.md) | The 8 build steps and the lessons learned |
| – | [Requirements](docs/requirements.md) and [UAT plan](docs/uat-plan.md) | What the system must do and how a business tester checks it |
| – | [Exercises](docs/exercises.md) | Ideas to extend the project, from easy to hard |

## Tech stack

| Area | Choice |
|---|---|
| API and worker | ASP.NET Core 10 minimal API, hosted background worker, SQL-table job queue |
| Data | EF Core 10: SQLite for development, Azure SQL in the cloud with row-level security |
| Documents | Azure Blob Storage (local folder in development), SHA-256 per file |
| Extraction | Azure AI Content Understanding `prebuilt-invoice`, Azure AI Document Intelligence, PdfPig |
| Excel | ClosedXML |
| Screens | React 19, TypeScript, Vite, TanStack Query, MSAL (Microsoft sign-in) |
| Tests | xUnit, Vitest, Playwright-core walk-through |
| Azure | App Service (Linux), Azure SQL, Storage, Application Insights, Entra ID, managed identity |
| Delivery | Bicep, GitHub Actions (CI and manual deploy with OpenID Connect) |

## Repository layout

```
src/
  Ears.Domain           Entities: StandardInvoice, InvoiceRecord, EnvironmentalActivity, ReportingPeriod ...
  Ears.Application      Pure logic: vendor adapters, line rules, company resolver, validator, kg calculator
  Ears.Infrastructure   EF Core, migrations, engines (Azure AI), job queue, storage, Excel, monthly close
  Ears.Api              HTTP endpoints, sign-in, background worker, serves the screens
  Ears.ExtractionPoc    Console app that compares extraction engines on the sample invoices
web/                    React screens (built into src/Ears.Api/wwwroot)
tests/                  Unit and integration tests
config/                 calculation-rules.json, companies.json
samples/                Fictional invoices, expected results (ground truth), saved engine output
deploy/                 Bicep, Entra app script, SQL grant script
.github/workflows/      CI and deploy pipelines
docs/                   The guides above
```

## License

MIT, see [LICENSE](LICENSE).
