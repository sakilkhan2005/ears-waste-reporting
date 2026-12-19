# Requirements

The functional requirements the system was built against. The UAT plan ([uat-plan.md](uat-plan.md)) checks each one.

| ID | Requirement | Priority | Built |
|---|---|---|---|
| FR-01 | Users can upload multiple PDF invoices in one action and track their processing status | Must | ✓ |
| FR-02 | Each file is stored unchanged with a SHA-256 hash; duplicate files are detected and blocked | Must | ✓ |
| FR-03 | Duplicate invoices (same vendor + invoice number) are detected even if the file differs | Must | ✓ |
| FR-04 | Extract the header (vendor, number, date, customer, totals) and all service lines with page references | Must | ✓ |
| FR-05 | Vendor formats are normalised to one Standard Invoice model through a vendor adapter | Must | ✓ |
| FR-06 | Lines are classified (waste activity, or excluded charge/note) with vendor-aware rules | Must | ✓ |
| FR-07 | Related lines (such as a levy for waste already counted) are never counted as a separate activity | Must | ✓ |
| FR-08 | Each activity is mapped to a company and responsible branch; unknown mappings are flagged, never guessed | Must | company ✓, branch ✗ |
| FR-09 | One service line can be allocated across several branches with an approved rule | Should | ✗ |
| FR-10 | Waste and water quantities are calculated with versioned rules (W001–W003, WT001–WT003, EX001–EX002) | Must | waste ✓, water ✗ |
| FR-11 | Extracted, corrected and calculated values are all kept; the reported value follows a fixed precedence | Must | ✓ |
| FR-12 | Validation checks missing data, duplicates, mappings, units and arithmetic, and raises exceptions | Must | ✓ |
| FR-13 | The review screen shows the original PDF beside the extracted data, with the source page per line | Must | ✓ (no jump-to-page yet) |
| FR-14 | Authorised users can correct, revalidate and approve; approval is for environmental data, not payment | Must | assign/approve/reject ✓, field edit ✗ |
| FR-15 | A monthly Excel report is generated from approved records only (7 worksheets) | Must | ✓ |
| FR-16 | Closing a month creates an immutable snapshot; reopening creates a new version | Must | ✓ |
| FR-17 | Admins maintain vendors, mappings, bin weights and parameters with effective dates and approval | Must | JSON files only |
| FR-18 | Full audit history: who uploaded, what was extracted, what changed, who approved, which rules, which report | Must | ✓ |
| FR-19 | Search and filter invoices; dashboard of monthly status | Should | status/company filter ✓ |
| FR-20 | Failed jobs can be retried; extraction can be re-run without re-uploading | Should | automatic retries ✓, button ✗ |

The ✗ items are good next steps, see [exercises.md](exercises.md).

## Acceptance targets

| Test | Target |
|---|---|
| Invoice headers | 100% correct after validation |
| Service line extraction | No missing reportable activity after review |
| Waste calculation | 100% correct against the approved rules |
| Duplicate prevention | No activity reported twice |
| Unknown company or branch | Flagged rather than guessed |
| Audit traceability | Every reported activity linked to its source PDF, page and line |
| Excel output | Approved by the business owner |

These are targets for **validated** output, not for raw AI extraction accuracy.

## Non-functional

| Area | Requirement |
|---|---|
| Security | Microsoft Entra ID sign-in, role-based access, company data separated in app and database |
| Audit | Original PDFs and issued reports never change; every action recorded |
| Hosting | Azure, managed identity, no secrets in code |
| Operability | Health checks, Application Insights, retries for transient failures |
