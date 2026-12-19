using Ears.Application.Evaluation;
using Ears.Application.Validation;
using Ears.Domain.Invoices;

namespace Ears.UnitTests;

public class ValidatorAndScorerTests
{
    private static StandardInvoice Invoice(params decimal[] amounts) => new()
    {
        InvoiceNumber = "1", VendorName = "V", BillToName = "B", InvoiceDate = new DateOnly(2026, 1, 31),
        SubtotalExGst = 100m, Gst = 10m, TotalIncGst = 110m,
        Lines = amounts.Select((a, i) => new InvoiceLine { LineNo = i + 1, AmountExGst = a, Quantity = 1 }).ToList(),
    };

    [Fact]
    public void Detects_lines_that_do_not_add_up_to_the_subtotal() =>
        Assert.Contains(new InvoiceValidator().Validate(Invoice(60m, 30m)), i => i.Code == "TOTAL_MISMATCH");

    [Fact]
    public void Carried_forward_subtotal_rows_are_not_counted()
    {
        var invoice = Invoice(60m, 40m);
        invoice.Lines.Add(new InvoiceLine { LineNo = 3, Description = "Continued...", AmountExGst = 60m, LineType = LineType.Subtotal });
        Assert.DoesNotContain(new InvoiceValidator().Validate(invoice), i => i.Code == "TOTAL_MISMATCH");
    }

    [Fact]
    public void Flags_low_confidence_fields()
    {
        var invoice = Invoice(100m);
        invoice.FieldConfidence["InvoiceId"] = 0.42;
        Assert.Contains(new InvoiceValidator().Validate(invoice), i => i.Code == "LOW_CONFIDENCE");
    }

    [Fact]
    public void Perfect_extraction_scores_100_percent()
    {
        var truth = GroundTruth.Load(Path.Combine(TestPaths.GroundTruth, "Northgate_Invoice_12920483.json"));
        var score = ExtractionScorer.Score(truth, truth.Invoice, "test");
        Assert.Equal(1.0, score.HeaderAccuracy);
        Assert.Equal(1.0, score.LineRecall);
    }

    [Fact]
    public void Missing_lines_reduce_recall()
    {
        var truth = GroundTruth.Load(Path.Combine(TestPaths.GroundTruth, "Riverbend_Waste_Invoice_670004.json"));
        var partial = new StandardInvoice { Lines = truth.Invoice.Lines.Take(3).ToList() };
        var score = ExtractionScorer.Score(truth, partial, "test");
        Assert.Equal(0.5, score.LineRecall);
    }
}
