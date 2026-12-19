# 6. Extraction and vendor adapters

## Engines

| Engine | Setting | What it returns | Used for |
|---|---|---|---|
| Content Understanding `prebuilt-invoice` | `cu` | Markdown (text + HTML tables) and invoice fields | Main engine |
| Document Intelligence `prebuilt-invoice` | `di` | Markdown and invoice fields with confidence | Fallback |
| Replay | `replay` | Saved Content Understanding markdown from `samples/engine-output` | Offline development and tests |
| Local PDF text (PdfPig) | `local` | The PDF's text layer | Checks a PDF has real text (not a scan) |

`Extraction:Engines` sets the order. `EngineChain` tries each engine that is configured until one succeeds. An engine
without an endpoint is skipped. With an empty key, the Azure engines sign in with Entra ID (your `az login` locally,
the managed identity in Azure).

On the samples, Content Understanding found all 163 lines of the longest invoice; Document Intelligence's invoice
model found 68. That is why it's the main engine.

## From engine output to StandardInvoice

1. `InvoiceProcessor` asks each adapter `CanHandle(text)`. A vendor is recognised by its **ABN** (digits may be
   spaced), or by its name when it prints no ABN (Riverbend).
2. **Tier 1, adapter found:** it reads the header, lines and totals from the markdown tables using fixed rules for that
   layout, and falls back to the engine's generic fields for anything it can't find.
3. **Tier 2, no adapter:** the engine's generic fields are used and the invoice **always** goes to review.
4. `LineRules` classifies each line as **Service**, **Charge** (fuel levy, washing, transport, delivery, service
   declined), **Note** or **Subtotal** ("Continued..."). It also reads quantities, tonnes and bin sizes written inside
   descriptions, such as `3 x BAG`, `8.25 tonnes` or `240L`.
5. `CompanyResolver` checks, in order: vendor account number → bill-to ABN → bill-to name aliases. A name match is
   cross-checked against the whole document. If two group companies are named (Riverbend), the result is **Ambiguous**.
6. `InvoiceValidator`: lines add up to the subtotal, subtotal + GST = total, quantity × price = amount.
7. `DocumentProcessor` checks for a duplicate invoice (same vendor + invoice number) and saves **Ready** or **NeedsReview**.

Engine confidence scores are only used for Tier 2 with Document Intelligence. Content Understanding reported 30–40%
confidence on values that were correct, so they aren't useful as a gate; the arithmetic checks are.

## Tutorial: add a vendor

Say a new vendor, "Lakeside Skips", starts sending invoices.

1. **Get a sample** PDF and run the engine once to save its output:
   ```bash
   dotnet run --project src/Ears.ExtractionPoc -- --engines cu --input <folder with the PDF>
   ```
   Copy the markdown from `poc-results` to `samples/engine-output/content-understanding/<File>.pdf.md`.
2. **Write the expected result** in `samples/ground-truth/<File>.json`: header, every line, totals, expected company.
   Make sure the lines add up to the subtotal.
3. **Create the adapter**: copy the closest one in `src/Ears.Application/Adapters/Vendors/`, for example
   `VoltcycleAdapter.cs` for one table with item codes. Set `VendorAbn` (or `NamePatterns` if there is no ABN), then
   read the header with `doc.Value("Invoice No")` and the line table with `doc.TablesWithColumns("Item Code", "Description")` and `table.Column("...")`.
4. **Register it** in `VendorAdapters.All()`. ABN adapters go first, name-only adapters last.
5. **Add it to the tests**: add the file to `VendorAdapterTests.Invoices`; the test compares your adapter's output
   with the ground truth line by line.
6. If its bins or waste types are new, add them to `config/calculation-rules.json` and check
   `WasteCalculatorTests`.
7. If you know the account number the vendor uses for one of your companies, add it to `config/companies.json`
   under `vendorAccounts`.

Run `dotnet test` until it's green. Then upload the PDF in the app and check the review screen.

## Where the code is

| What | File |
|---|---|
| Engines | `src/Ears.Infrastructure/Engines/*.cs` |
| Adapter base class and helpers | `src/Ears.Application/Adapters/VendorAdapter.cs` |
| Markdown table reader | `src/Ears.Application/Text/MarkdownDocument.cs` |
| Line classification | `src/Ears.Application/Extraction/LineRules.cs` |
| Company decision | `src/Ears.Application/Companies/CompanyResolver.cs` |
| Engine comparison tool | `src/Ears.ExtractionPoc` |

Next: [7. Testing](07-testing.md)
