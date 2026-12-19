# 1. What it does

## The problem

A group of companies (here: **Northwind Shredding**, **Contoso Health** and **Fabrikam Industrial**) must report
how much waste they produce each month, for greenhouse-gas (GHG) and sustainability reporting. The only source of
that data is the **invoices from waste vendors**, and every vendor writes them differently:

| Vendor (fictional) | What its invoice looks like | How kg is known |
|---|---|---|
| Northgate Medical Services | 5 pages, 163 lines, a weighed **KG** column | Weighed kg on each line |
| Northgate Waste | Hook-lift bin lifts over 3 pages | Bins × kg per bin (estimate) |
| Bayside Paper Recovery (BPR) | Bags and 1100 L bins with fuel levies between them | Bins/bags × kg per bin (estimate) |
| Voltcycle | E-waste by item code, kg in the quantity column | Quantity in KG |
| Harbourside Energy Recovery | One line: "8.25 tonnes at $167.44 per tonne" | Tonnes × 1000 |
| Summit Thermal Solutions | Pharmaceutical and cytotoxic waste in metric tons | Tonnes × 1000 |
| Riverbend Waste | "SIZE 1 BIN" with no weight, billed to two companies | Unknown, so a person must decide |

Doing this by hand means retyping hundreds of lines a month, and nobody can later prove where a number came from.

## The journey of one invoice

```mermaid
sequenceDiagram
  actor U as Uploader
  participant API
  participant Q as Job queue (SQL)
  participant W as Worker
  participant AI as Azure AI
  actor R as Reviewer
  actor A as Approver
  U->>API: Upload PDF(s)
  API->>API: SHA-256, store original, block exact duplicates
  API->>Q: Queue extraction job
  W->>Q: Claim job
  W->>AI: Analyse (Content Understanding, then Document Intelligence)
  AI-->>W: Markdown + fields
  W->>W: Vendor adapter → StandardInvoice
  W->>W: Company, validation, duplicate check, kg per line
  W-->>API: Ready, or NeedsReview with reasons
  R->>API: Review queue: PDF beside the lines, assign company, approve or reject
  A->>API: Close the month → Excel v1 (SHA-256, write-once)
```

**Statuses:** `Ready` (nothing doubtful), `NeedsReview` (a person must look), `Approved`, `Rejected`.
Only **Ready** and **Approved** invoices count in reports, and only **Approved** ones go into a closed month.

## The screens

| Screen | What you can do |
|---|---|
| **Upload** | Drag in PDFs, optionally choose the company, watch each go Queued → Extracted |
| **Invoices** | Every invoice you may see, filtered by status and company |
| **Review queue** | Invoices that need a person, with the reasons ("company unclear", "no weight for SIZE1 bin", "totals don't add up") |
| **Invoice** | The original PDF next to the extracted lines; kg per line and how it was worked out; assign company, approve, reject, recalculate; audit trail |
| **Waste report** | kg by company, month, waste stream and treatment; estimated share; CSV download |
| **Rules** | The bin weights, waste streams and exclusions in use |
| **Monthly close** | Each company's months: download draft or issued workbook, close, reopen, see versions; group workbook |

### Screenshots

**Review:** the original PDF beside the extracted lines, with the reasons a person is needed.

![Review screen](images/05-riverbend-review.png)

**kg per line:** a 163-line invoice with weighed kg; charges like bin washing are excluded.

![Lines and kg](images/07-northgate-medical-lines-kg.png)

**Waste report** by company, month, waste stream and treatment.

![Waste report](images/10-report-all.png)

**Monthly close** with issued versions.

![Monthly close](images/13-closed-v1-versions.png)

## Key ideas you'll meet in the code

- **StandardInvoice**: one shape for every vendor, so everything after extraction is vendor-independent.
- **Vendor adapter**: a small class per vendor layout that turns the AI's output into a StandardInvoice.
- **Line classification**: Service lines can become waste activities; charges (fuel levy, bin washing), notes and
  subtotals never do.
- **Environmental activity**: one kg figure per service line, with its method, rules version and a plain-English basis
  such as `12 × 240L × 24 kg/bin`.
- **Nothing is guessed**: unknown company, unknown bin weight, or totals that don't add up always go to a person.
- **Immutable monthly snapshot**: closing a month writes the workbook once and records its SHA-256; changes need a
  reopen with a reason and give a new version.
- **Two walls between companies**: the API filters by the user's roles, and the database enforces row-level security.

Next: [2. Architecture](02-architecture.md)
