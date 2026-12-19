# 10. How it was built, step by step

The project was built in eight steps, each one working and tested before the next started. You'll see "step N" in
some code comments. Rebuilding it in the same order is a good way to learn: each step adds one layer.

| Step | What was added | Main code | What you learn |
|---|---|---|---|
| 1 | Requirements, sample invoices with expected results (ground truth) | `samples/`, [requirements.md](requirements.md) | Start from real examples and a definition of "correct" |
| 2 | Extraction proof of concept: run every engine on every sample and score it | `src/Ears.ExtractionPoc`, `Infrastructure/Engines` | Choose technology on evidence, not on marketing |
| 3 | `StandardInvoice` model and one adapter per vendor; line classification; company resolution; validation | `Ears.Domain`, `Ears.Application` | Keep business logic pure and unit-testable |
| 4 | API, database, job queue worker, Blob storage, audit, multi-company with row-level security | `Ears.Api`, `Infrastructure/Persistence`, `Infrastructure/Jobs` | Background processing, EF Core migrations, defence in depth |
| 5 | Calculation rules file and kg per line; waste report and CSV | `Application/Calculation`, `config/calculation-rules.json` | Configurable, versioned, traceable business rules |
| 6 | React screens: upload, invoices, review with the PDF beside the data, report, rules | `web/` | A real front end on a typed API with TanStack Query |
| 7 | Monthly Excel workbook, close and reopen with immutable versioned snapshots | `Infrastructure/Reporting` | Audit-proof reporting and locking |
| 8 | Microsoft sign-in, API hardening, Bicep, CI/CD, UAT plan, deployment to Azure | `deploy/`, `.github/workflows`, `Api/Security` | Production readiness on Azure |

## Lessons worth remembering

- **Measure engines on your own documents.** The invoice models differ a lot on long multi-page tables.
- **Don't trust AI confidence scores blindly.** Correct values came back with 30–40% confidence; arithmetic checks
  (lines add up to the subtotal) were a far better signal.
- **Never guess.** Every unknown (company, bin weight, totals) goes to a person with a clear reason.
- **Keep the original.** Store the PDF unchanged with its hash, keep extracted and calculated values apart, and record
  the rules version on every number.
- **Two walls are better than one.** App-level filters plus database row-level security.
- **Make the offline path first-class.** Saved engine output lets anyone run and test the whole system for free.
- **Write down every deployment problem.** The fixes in [4. Deploy to Azure](04-deploy-to-azure.md) came from a
  real first deployment.
