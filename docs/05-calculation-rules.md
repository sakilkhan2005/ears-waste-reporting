# 5. Calculation rules

Every kilogram in a report comes from **one invoice line** and **one rule**, and records both. The numbers come from
`config/calculation-rules.json`, so bin weights or waste streams can change without a code change.

## Order of rules for each line

| Rule | When | kg | Estimate? |
|---|---|---|---|
| **EX001** | Description matches a landfill or waste levy | Excluded: the waste is already counted on its own line | – |
| **EX002** | The line is a Charge, Note or Subtotal (fuel levy, bin washing, transport, "Continued...") | Excluded | – |
| **W001** | The invoice gives a weighed kg (a KG column, or quantity in KG) | That kg | Actual |
| **W003** | The unit is tonnes or metric tons | tonnes × 1,000 | Actual |
| **W002** | A bin count and a bin size (or bags) | count × kg per bin from the rules | **Estimate** |

Credit lines (negative amounts) give negative kg. The **waste stream** and **treatment** come from the first
`wasteStreams` entry whose words appear in the description (optionally only for named vendors).

Each activity stores the method, the factor, the rules **version**, and a plain-English **basis**, for example
`12 × 240L × 24 kg/bin (rules 2026-12-16.1)`. That answers "where did this number come from?" for any auditor.

## Nothing is guessed

A service line with an unknown bin size, no quantity, or no matching waste stream does **not** get a made-up number.
It adds a `Calculation:` review reason and the invoice goes to **NeedsReview**. In the samples, Riverbend's `SIZE 1 BIN`
has no approved weight, so it waits for a person.

The waste report counts **Ready** and **Approved** invoices. kg on invoices still in review is shown separately, and
rejected invoices are left out. The month is the line's service date, or the invoice date when the line has none.

## The rules file

```jsonc
{
  "version": "2026-12-16.1",          // stored on every activity
  "status": "DRAFT - ...",            // reports say DRAFT until approvedBy is filled in
  "approvedBy": null,
  "binWeights":   [ { "binSize": "240L", "kgPerBin": 24 }, { "binSize": "1100L", "kgPerBin": 110, "aliases": ["1100G"] } ],
  "wasteStreams": [ { "id": "CLINICAL", "name": "Clinical waste", "treatment": "Thermal treatment", "match": ["clinical"] } ],
  "excludedLines":[ { "rule": "EX001", "match": ["landfill levy", "waste levy"] }, { "rule": "EX002", "lineTypes": ["Charge","Note","Subtotal"] } ]
}
```

The bin weights in this repository are **examples**, not real conversion factors. In production, a sustainability
lead would approve them, set `approvedBy`, and bump `version`.

To change a rule: edit the file, restart the API, then use **Recalculate** on invoices that are still open. Approved
invoices in a closed month are locked: reopen the month first.

`Reporting:AllowCloseWithDraftRules` is `true` in Development and `false` in production, so no audited report is
issued on DRAFT rules.

## Where the code is

| What | File |
|---|---|
| Loading and matching rules | `src/Ears.Application/Calculation/CalculationRules.cs` |
| The calculator (pure, unit-tested) | `src/Ears.Application/Calculation/WasteCalculator.cs` |
| Saving activities, review reasons, recalculation | `src/Ears.Infrastructure/Jobs/CalculationService.cs` |
| Tests on all 7 sample invoices | `tests/Ears.UnitTests/WasteCalculatorTests.cs` |

Next: [6. Extraction and vendor adapters](06-extraction-and-adapters.md)
