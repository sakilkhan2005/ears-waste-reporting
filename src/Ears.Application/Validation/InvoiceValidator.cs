using Ears.Domain.Invoices;

namespace Ears.Application.Validation;

public enum Severity { Info, Warning, Error }

public sealed record ValidationIssue(string Code, Severity Severity, string Message);

/// <summary>
/// Checks that run on every extracted invoice before it can be reviewed.
/// The totals check is the most valuable one: if the lines do not add up to the printed subtotal, something was missed.
/// </summary>
public sealed class InvoiceValidator(double minimumConfidence = 0.80, decimal tolerance = 0.05m)
{
    /// <param name="checkConfidence">
    /// False when the engine's confidence scores are not calibrated (Content Understanding reports 30-40% on values
    /// that are correct) or when a vendor adapter read the values with fixed rules. The totals and line checks then
    /// decide whether the invoice needs review.
    /// </param>
    public IReadOnlyList<ValidationIssue> Validate(StandardInvoice invoice, bool checkConfidence = true)
    {
        var issues = new List<ValidationIssue>();
        Require(invoice.InvoiceNumber, "Invoice number");
        Require(invoice.VendorName, "Vendor name");
        Require(invoice.BillToName, "Bill-to name");
        if (invoice.InvoiceDate is null) issues.Add(new("MISSING_FIELD", Severity.Error, "Invoice date is missing."));
        if (invoice.SubtotalExGst is null && invoice.TotalIncGst is null)
            issues.Add(new("MISSING_TOTAL", Severity.Error, "Neither subtotal nor total was extracted."));

        var counted = invoice.Lines.Where(l => l.LineType is LineType.Service or LineType.Charge).ToList();
        if (counted.Count == 0) issues.Add(new("NO_LINES", Severity.Error, "No invoice lines were extracted."));

        var lineSum = counted.Sum(l => l.AmountExGst ?? 0m);
        if (invoice.SubtotalExGst is { } subtotal && counted.Count > 0 && Math.Abs(lineSum - subtotal) > tolerance)
            issues.Add(new("TOTAL_MISMATCH", Severity.Error,
                $"Lines add up to {lineSum:N2} but the invoice subtotal is {subtotal:N2} (difference {lineSum - subtotal:N2})."));

        if (invoice is { SubtotalExGst: { } s, Gst: { } g, TotalIncGst: { } t } && Math.Abs(s + g - t) > tolerance)
            issues.Add(new("GST_MISMATCH", Severity.Warning, $"Subtotal {s:N2} + GST {g:N2} does not equal total {t:N2}."));

        foreach (var line in counted)
        {
            if (line is { Quantity: { } q, UnitPrice: { } p, AmountExGst: { } a } && p != 0 && Math.Abs(q * p - a) > Math.Max(tolerance, a * 0.01m))
                issues.Add(new("LINE_MATH", Severity.Warning, $"Line {line.LineNo}: {q} x {p} is not {a}."));
            if (line.LineType == LineType.Service && line.Quantity is null && line.WeightKg is null)
                issues.Add(new("NO_QUANTITY", Severity.Warning, $"Line {line.LineNo} \"{line.Description}\" has no quantity or weight."));
            if (checkConfidence && line.Confidence is { } c && c < minimumConfidence)
                issues.Add(new("LOW_CONFIDENCE", Severity.Warning, $"Line {line.LineNo} extracted with confidence {c:P0}."));
        }

        foreach (var (field, confidence) in invoice.FieldConfidence.Where(f => checkConfidence && f.Value < minimumConfidence))
            issues.Add(new("LOW_CONFIDENCE", Severity.Warning, $"{field} extracted with confidence {confidence:P0}."));

        return issues;

        void Require(string? value, string label)
        {
            if (string.IsNullOrWhiteSpace(value)) issues.Add(new("MISSING_FIELD", Severity.Error, $"{label} is missing."));
        }
    }
}
