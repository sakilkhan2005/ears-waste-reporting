# Exercises

Ideas to extend EARS, roughly from easy to hard. Each one touches a different part of the stack.

## Easy

1. **Add a waste stream.** Add "Green waste" to `config/calculation-rules.json` with match words such as "garden",
   and a unit test in `WasteCalculatorTests` with a made-up line. *(rules file, unit tests)*
2. **Vendor filter on the Invoices screen.** The API already returns `vendorName`; add a dropdown next to the status
   filter. *(React, TanStack Query)*
3. **Jump to page.** On the Invoice screen, clicking a line's page number should move the PDF viewer to that page
   (hint: `#page=N` on the PDF URL). *(React)*

## Medium

4. **Retry button for failed jobs** (FR-20). Add `POST /api/documents/{id}/retry` that re-queues the job, a button on
   the Upload screen, and an integration test. *(minimal API, job queue)*
5. **A new vendor.** Design a fictional invoice layout, generate a PDF, write ground truth, and follow the
   [add a vendor tutorial](06-extraction-and-adapters.md#tutorial-add-a-vendor). *(adapters, tests)*
6. **Edit an extracted field** (FR-14). Let a reviewer correct a line's quantity; keep the original value, store the
   correction with who and why, recalculate kg. *(domain model, audit, EF migration)*
7. **Water invoices** (FR-10, WT001–WT003). Add water rules (kL → kL, or meter readings) and a water section in the
   report. *(calculator, report)*

## Hard

8. **Branch mapping** (FR-08/09). Map each service site to a responsible branch with effective dates, flag unknown
   sites, and allow splitting one line across branches by percentage. *(data model, review UI, reporting)*
9. **Admin screens with approval** (FR-17). Move bin weights and mappings from JSON into tables, edited in the app,
   with a second person approving changes and a new rules version on approval. *(full stack)*
10. **Scale the worker out.** Run the worker as a separate Azure Container App and replace the SQL queue with Azure
    Service Bus. Measure throughput. *(Azure, messaging)*
11. **Power BI.** Build a report on the `Activities` table with row-level security that matches the app roles.
12. **Emission factors.** Add kg CO2-e per waste stream and treatment, and show emissions next to kg.
