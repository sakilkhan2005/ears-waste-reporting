using System.Text.RegularExpressions;
using Ears.Domain.Invoices;

namespace Ears.Application.Evaluation;

public sealed record FieldScore(string Field, string? Expected, string? Actual, bool Match);

public sealed record ScoreCard(
    string File,
    string Engine,
    IReadOnlyList<FieldScore> HeaderFields,
    int ExpectedLines,
    int ExtractedLines,
    int MatchedLines,
    int MatchedQuantities)
{
    public double HeaderAccuracy => HeaderFields.Count == 0 ? 0 : HeaderFields.Count(f => f.Match) / (double)HeaderFields.Count;
    public double LineRecall => ExpectedLines == 0 ? 1 : MatchedLines / (double)ExpectedLines;
    public double QuantityAccuracy => MatchedLines == 0 ? 0 : MatchedQuantities / (double)MatchedLines;
}

/// <summary>Scores an engine's output against the manually verified ground truth.</summary>
public static class ExtractionScorer
{
    public static ScoreCard Score(GroundTruth truth, StandardInvoice actual, string engine)
    {
        var e = truth.Invoice;
        var header = new List<FieldScore>
        {
            Text("InvoiceNumber", e.InvoiceNumber, actual.InvoiceNumber),
            new("InvoiceDate", e.InvoiceDate?.ToString("yyyy-MM-dd"), actual.InvoiceDate?.ToString("yyyy-MM-dd"), e.InvoiceDate == actual.InvoiceDate),
            Contains("VendorName", e.VendorName, actual.VendorName),
            Contains("BillToName", e.BillToName, actual.BillToName),
            Money("SubtotalExGst", e.SubtotalExGst, actual.SubtotalExGst),
            Money("Gst", e.Gst, actual.Gst),
            Money("TotalIncGst", e.TotalIncGst, actual.TotalIncGst),
        };

        // Greedy line matching on amount (and quantity when amounts are missing), in document order.
        var remaining = actual.Lines.Where(l => l.LineType != LineType.Subtotal).ToList();
        int matched = 0, quantities = 0;
        foreach (var line in e.Lines)
        {
            var hit = remaining.FirstOrDefault(a =>
                line.AmountExGst is { } amt ? a.AmountExGst is { } x && Math.Abs(x - amt) <= 0.01m
                                             : Same(a.Quantity, line.Quantity) || Same(a.WeightKg, line.WeightKg));
            if (hit is null) continue;
            matched++;
            var nothingExpected = line.Quantity is null && line.WeightKg is null;
            if (nothingExpected || Same(hit.Quantity, line.Quantity) || Same(hit.WeightKg, line.WeightKg) || Same(hit.Quantity, line.WeightKg)) quantities++;
            remaining.Remove(hit);
        }

        return new ScoreCard(truth.File, engine, header, e.Lines.Count, actual.Lines.Count, matched, quantities);
    }

    private static bool Same(decimal? a, decimal? b) => a is { } x && b is { } y && Math.Abs(x - y) <= 0.001m;
    private static string Norm(string? s) => Regex.Replace(s ?? "", "[^A-Za-z0-9]", "").ToUpperInvariant();

    private static FieldScore Text(string f, string? exp, string? act) => new(f, exp, act, Norm(exp) == Norm(act));

    private static FieldScore Contains(string f, string? exp, string? act)
    {
        var (x, y) = (Norm(exp), Norm(act));
        return new(f, exp, act, x.Length > 0 && y.Length > 0 && (x.Contains(y) || y.Contains(x)));
    }

    private static FieldScore Money(string f, decimal? exp, decimal? act) =>
        new(f, exp?.ToString("N2"), act?.ToString("N2"), exp is null ? act is null : act is { } a && Math.Abs(a - exp.Value) <= 0.01m);
}
