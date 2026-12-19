# User acceptance test plan

This plan is for the Business testers (sustainability / GHG reporting team) and the approver. It checks the
system against the functional requirements FR-01 to FR-20 and the acceptance targets in [requirements.md](requirements.md). Run it in the **dev** Azure environment after the first deployment
(see [04-deploy-to-azure.md](04-deploy-to-azure.md)), signed in with real Entra ID accounts.

All 7 test invoices are fictional **TEST SAMPLE** documents. Use them only in a dev or test environment.

## 1. Test accounts

Make one test account per row and give it the app roles in Entra ID (Enterprise applications → EARS →
Users and groups). Use groups in production.

| Tester | App roles | Used for |
|---|---|---|
| T1 Group admin | Company.All, Invoice.Upload, Invoice.Review, Report.Approve | Most tests, group workbook |
| T2 CONTOSO uploader | Company.CONTOSO, Invoice.Upload | Company isolation, upload |
| T3 NORTHWIND reviewer | Company.NORTHWIND, Invoice.Review | Review limited to one company |
| T4 CONTOSO approver | Company.CONTOSO, Report.Approve | Monthly close and reopen |
| T5 No roles | (none) | Access refused |

## 2. Test data

| File (samples/invoices) | Vendor | Invoice date | Expected company | Expected result after upload |
|---|---|---|---|---|
| BPR_Recycling_Invoice_INV0211044.pdf | Bayside Paper Recovery | 31 Aug 2026 | CONTOSO (account CONTOSOHLTH) | Ready, 785 kg |
| Northgate_Medical_Invoice_2452151.pdf | Northgate Medical | 31 Jan 2026 | CONTOSO (account C-051873) | Ready, 163 lines, subtotal $56,175.26, 31,482.6 kg |
| Northgate_Invoice_12920483.pdf | Northgate | 31 May 2026 | NORTHWIND (account 80412265) | Ready, 138,000 kg |
| Voltcycle_Invoice_121227.pdf | Voltcycle | 18 Jun 2026 | NORTHWIND (account NWSHPT01) | Ready, 744 kg |
| Harbourside_Energy_Recovery_Invoice_1257.pdf | Harbourside Energy Recovery | 10 Sep 2026 | NORTHWIND (ABN) | Ready, 8,250 kg |
| Riverbend_Waste_Invoice_670004.pdf | Riverbend Waste | 31 Jul 2026 | none found | **Needs review**: company unknown, SIZE1 bin has no weight |
| Summit_Thermal_Solutions_Invoice_STS_APRIL_2025_LAKESIDE.pdf | Summit Thermal Solutions | 30 Apr 2025 | CONTOSO (name "Contoso Health Solutions") | Ready, 2,784 kg |

The kg figures use `config/calculation-rules.json`, which is still **DRAFT**. Test case UAT-10 is the Business
check of those rules. None of the test invoices is for FABRIKAM, so FABRIKAM is tested only through access rules.

## 3. Test cases

Record each result as Pass, Fail or Blocked in the "Result" column, with the tester, date and a note for any Fail.

### Sign-in and access

| ID | Requirement | Steps | Expected result | Result |
|---|---|---|---|---|
| UAT-01 | Security (security) | Open the site in a private window. | Microsoft sign-in page appears. After sign-in the screens open with your name and a Sign out button. No user switcher is shown. | |
| UAT-02 | Security | Sign in as T5 (no roles). | Sign-in is refused by Entra ID ("not assigned to the application"), or every screen shows "not allowed". | |
| UAT-03 | Security, multi-company | Sign in as T2. Open Invoices after T1 has uploaded all 7. | Only CONTOSO invoices are listed (BPR, Northgate Medical, Summit). Opening a NORTHWIND invoice link directly gives "not found". | |
| UAT-04 | Security | As T2, try to upload a file for FABRIKAM. | Refused (no FABRIKAM access). Upload for CONTOSO works. | |
| UAT-05 | Security | Sign out, then press Back in the browser. | No data is shown; sign-in is asked for again. | |

### Upload and extraction

| ID | Requirement | Steps | Expected result | Result |
|---|---|---|---|---|
| UAT-06 | FR-01, FR-02 | As T1, upload all 7 PDFs in one go (Upload screen). | All 7 are accepted and show Processing, then Extracted within a few minutes. | |
| UAT-07 | FR-02 | Upload BPR_Recycling_Invoice_INV0211044.pdf again. | Refused as a duplicate file (same SHA-256). No second invoice appears. | |
| UAT-08 | FR-03 | Upload a copy of an invoice that has been re-saved (different file, same vendor and number). | Flagged as a duplicate invoice and sent to review, not counted twice. | |
| UAT-09 | FR-04, FR-05, acceptance targets "Invoice headers" | For each of the 7 invoices, compare vendor, invoice number, date, customer/site and totals with the PDF. | Matches table 2 and the PDF exactly (100% after validation). | |
| UAT-10 | FR-06, FR-10, acceptance targets "Waste calculation" | Open the Rules screen and the Waste report. Check every line's method (W001/W002/W003) and kg against the PDF. | Each kg figure agrees with the rule. Totals match table 2. Business signs off the rules file (then it can be marked Approved). | |
| UAT-11 | FR-07, FR-06 | Open Harbourside or Northgate. Find levy, charge and subtotal lines. | They are shown as excluded (EX001 or EX002) and add 0 kg. | |
| UAT-12 | FR-04, acceptance targets "Service line extraction" | For Northgate Medical (163 lines), compare the line count and subtotal with the PDF. | 163 lines, subtotal $56,175.26. No reportable line is missing. | |

### Review and approval

| ID | Requirement | Steps | Expected result | Result |
|---|---|---|---|---|
| UAT-13 | FR-08, acceptance targets "Unknown branch" | Open the Review queue. | Riverbend is listed with the reasons "company not found" and "no weight for bin SIZE1". It is not guessed. | |
| UAT-14 | FR-13 | Open Riverbend. | The PDF is shown beside the extracted data, and each line shows the page it came from. | |
| UAT-15 | FR-14 | As T3 (NORTHWIND reviewer), try to assign Riverbend to NORTHWIND. | Refused (the invoice has no company you can see). As T1, assign it to CONTOSO with a reason. | |
| UAT-16 | FR-14 | As T1, approve 6 Ready invoices. Reject one and enter a reason. | Status changes and the reject reason is kept. (Approval is for environmental data only, not payment.) | |
| UAT-17 | FR-11 | Open an approved invoice and look at the line detail. | Extracted, calculated and chosen values are shown; the rule version is recorded. | |

### Monthly report and close

| ID | Requirement | Steps | Expected result | Result |
|---|---|---|---|---|
| UAT-18 | FR-15, acceptance targets "Excel output" | As T4, open Monthly close, CONTOSO, April 2025. Download the draft workbook. | 7 sheets, marked DRAFT, with only approved records. Business reviews the layout. | |
| UAT-19 | FR-16 | Try to close a month that has an invoice still in Ready or Needs review. | Close is refused with the list of invoices to finish first. | |
| UAT-20 | FR-16 | Approve the remaining invoices for the month, then close it with a note. | Version v1 is issued. The file name is EARS_CONTOSO_2025-04_v1.xlsx and the SHA-256 is shown. | |
| UAT-21 | FR-16 | After closing, try to approve or recalculate an invoice in that month. | Refused: the month is closed. | |
| UAT-22 | FR-16 | Reopen the month without a reason, then with a reason. Close it again. | Without a reason it is refused. With a reason it reopens. The second close gives v2; v1 can still be downloaded unchanged. | |
| UAT-23 | FR-16 | Upload a new invoice dated in a closed month, then try to approve it. | Approval is refused with "month is closed, reopen it first". The issued report does not change. | |
| UAT-24 | FR-15 | As T1, download the group workbook for a month. As T4, try the same. | T1 gets it. T4 is refused (Company.All only). | |

### Audit, search and operations

| ID | Requirement | Steps | Expected result | Result |
|---|---|---|---|---|
| UAT-25 | FR-18, acceptance targets "Audit traceability" | Open an approved invoice's history, and the Audit sheet of the issued workbook. | Each step (upload, extraction, assignment, approval, close) shows who, when and what. Each reported kg row links to invoice, page and line. | |
| UAT-26 | FR-19 | On Invoices, filter by company and status. On Monthly close, check each month's status. | Lists filter correctly. | |
| UAT-27 | FR-20 | (IT) Stop access to the extraction service briefly, upload one file, then restore it. | The job is retried (3 attempts) and ends Failed with the error if access is not back in time. | |
| UAT-28 | acceptance targets "Duplicate prevention" | After UAT-07 and UAT-08, open the Waste report. | No invoice or kg is counted twice. | |

## 4. Not in this release (known gaps)

These requirements are **not built yet**. They are listed so the Business can decide whether they block go-live.

| Requirement | What exists today | Gap |
|---|---|---|
| FR-08 branch mapping | Company is mapped and unknown companies are flagged | No customer/site → responsible **branch** table yet |
| FR-09 allocation across branches | – | Not built (Should) |
| FR-10 water rules WT001–WT003 | Waste rules W001–W003, EX001–EX002 | No water invoices in the test set; water rules not built |
| FR-13 jump to source page | Page number per line; PDF beside the data | Clicking a field does not yet move the PDF to that page |
| FR-14 field correction | Assign company, approve, reject, recalculate | Reviewers cannot yet edit an extracted field on screen |
| FR-19 search | Filter by company and status; monthly status on Monthly close | No vendor or month filter, no dashboard |
| FR-17 admin maintenance | Rules and companies are versioned JSON files in the repo | No admin screens with effective dates and approval |
| FR-20 manual retry | Automatic retries (3) | No "retry" button for a Failed job; re-upload is blocked as duplicate |

## 5. Exit criteria

UAT passes when:

1. Every test in section 3 is Pass, or a Fail has an agreed workaround and a fix date.
2. Every acceptance targets target is met on the 7 test invoices: headers 100%, no missing reportable lines, waste kg 100%
   against the approved rules, no duplicates, unknown company flagged, every reported row traceable to its source.
3. The Business has approved `config/calculation-rules.json` (status changed from DRAFT) and the workbook layout.
4. The Business has decided on each gap in section 4.
5. The go-live checklist in [04-deploy-to-azure.md](04-deploy-to-azure.md) is complete.

| Role | Name | Decision | Date |
|---|---|---|---|
| Business owner | | | |
| GHG reporting lead | | | |
| IT / cloud platform | | | |
