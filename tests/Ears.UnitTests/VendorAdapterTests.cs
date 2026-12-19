using Ears.Application.Abstractions;
using Ears.Application.Adapters;
using Ears.Application.Companies;
using Ears.Application.Evaluation;
using Ears.Application.Processing;
using Ears.Application.Validation;
using Ears.Domain.Invoices;
using Ears.Infrastructure.Configuration;
using Ears.Infrastructure.Engines;

namespace Ears.UnitTests;

/// <summary>
/// Runs every vendor adapter on the markdown that Azure Content Understanding really returned for the test invoices
/// (recorded in samples/engine-output), and checks the result against the hand-verified ground truth.
/// </summary>
public class VendorAdapterTests
{
    private static readonly RecordedEngine Recorded = new(TestPaths.RecordedContentUnderstanding);
    private static readonly InvoiceProcessor Processor = CreateProcessor();

    private static InvoiceProcessor CreateProcessor()
    {
        var d = CompanyDirectory.Load(TestPaths.Companies);
        return new InvoiceProcessor(VendorAdapters.All(), new CompanyResolver(d.Companies, d.VendorAccounts), new InvoiceValidator());
    }

    public static TheoryData<string, string> Invoices => new()
    {
        { "BPR_Recycling_Invoice_INV0211044", "bpr-recycling" },
        { "Northgate_Medical_Invoice_2452151", "northgate-medical" },
        { "Northgate_Invoice_12920483", "northgate" },
        { "Voltcycle_Invoice_121227", "voltcycle" },
        { "Harbourside_Energy_Recovery_Invoice_1257", "harbourside-energy-recovery" },
        { "Riverbend_Waste_Invoice_670004", "riverbend-waste" },
        { "Summit_Thermal_Solutions_Invoice_STS_APRIL_2025_LAKESIDE", "summit-thermal" },
    };

    private static (ProcessedInvoice Result, GroundTruth Truth) Run(string name)
    {
        var truth = GroundTruth.Load(Path.Combine(TestPaths.GroundTruth, name + ".json"));
        return (Processor.Process(Recorded.Load(name + ".pdf")), truth);
    }

    [Theory]
    [MemberData(nameof(Invoices))]
    public void Picks_the_right_adapter(string name, string adapterKey)
    {
        var (result, _) = Run(name);
        Assert.Equal(ExtractionTier.VendorAdapter, result.Tier);
        Assert.Equal(adapterKey, result.AdapterKey);
    }

    [Theory]
    [MemberData(nameof(Invoices))]
    public void Reads_every_header_field_correctly(string name, string _)
    {
        var (result, truth) = Run(name);
        var score = ExtractionScorer.Score(truth, result.Invoice, "adapter");
        Assert.All(score.HeaderFields, f => Assert.True(f.Match, $"{f.Field}: expected '{f.Expected}', got '{f.Actual}'"));
    }

    [Theory]
    [MemberData(nameof(Invoices))]
    public void Reads_every_line_with_its_quantity(string name, string _)
    {
        var (result, truth) = Run(name);
        var score = ExtractionScorer.Score(truth, result.Invoice, "adapter");
        Assert.Equal(score.ExpectedLines, score.MatchedLines);
        Assert.Equal(score.MatchedLines, score.MatchedQuantities);
    }

    [Theory]
    [MemberData(nameof(Invoices))]
    public void Lines_add_up_to_the_printed_subtotal(string name, string _)
    {
        var (result, _) = Run(name);
        Assert.DoesNotContain(result.Issues, i => i.Severity == Severity.Error);
    }

    [Theory]
    [MemberData(nameof(Invoices))]
    public void Assigns_the_expected_company(string name, string _)
    {
        var (result, truth) = Run(name);
        if (truth.ExpectedCompany == "AMBIGUOUS")
        {
            Assert.False(result.Company.IsResolved);
            Assert.True(result.NeedsReview);
        }
        else
        {
            Assert.Equal(truth.ExpectedCompany, result.Company.CompanyCode);
            Assert.False(result.NeedsReview, string.Join("; ", result.ReviewReasons));
        }
    }

    [Fact]
    public void NorthgateMedical_keeps_page_numbers_and_skips_carried_forward_rows()
    {
        var (result, _) = Run("Northgate_Medical_Invoice_2452151");
        Assert.Equal(163, result.Invoice.Lines.Count);
        Assert.DoesNotContain(result.Invoice.Lines, l => l.Description!.StartsWith("Continued"));
        Assert.Equal(5, result.Invoice.Lines.Max(l => l.Page));
        Assert.Contains(result.Invoice.Lines, l => l.LineType == LineType.Charge && l.Description == "Bin / Pallet Washing");
    }

    [Fact]
    public void Riverbend_uses_amounts_excluding_gst()
    {
        var (result, _) = Run("Riverbend_Waste_Invoice_670004");
        Assert.All(result.Invoice.Lines, l => Assert.Equal(54.62m, l.AmountExGst));
        Assert.All(result.Invoice.Lines, l => Assert.Equal(60.08m, l.AmountIncGst));
    }

    [Fact]
    public void Unknown_vendor_goes_to_generic_extraction_and_review()
    {
        var engine = new StandardInvoice
        {
            VendorName = "Unknown Skips Pty Ltd", BillToName = "NORTHWIND SHREDDING PTY LTD", InvoiceNumber = "A1",
            InvoiceDate = new DateOnly(2026, 1, 1), SubtotalExGst = 10m, Gst = 1m, TotalIncGst = 11m,
            Lines = [new InvoiceLine { Description = "General waste 3m3 skip", AmountExGst = 10m, Quantity = 1 }],
        };
        var result = Processor.Process(new EngineResult("test", engine, "Unknown Skips Pty Ltd ABN 11 111 111 111", null, TimeSpan.Zero));
        Assert.Equal(ExtractionTier.Generic, result.Tier);
        Assert.True(result.NeedsReview);
        Assert.Equal("NORTHWIND", result.Company.CompanyCode);
    }

    [Fact]
    public void Content_understanding_confidence_is_not_used_as_a_review_rule()
    {
        var engine = new StandardInvoice
        {
            VendorName = "Unknown Skips Pty Ltd", BillToName = "NORTHWIND SHREDDING PTY LTD", InvoiceNumber = "A1",
            InvoiceDate = new DateOnly(2026, 1, 1), SubtotalExGst = 10m, Gst = 1m, TotalIncGst = 11m,
            Lines = [new InvoiceLine { Description = "General waste", AmountExGst = 10m, Quantity = 1 }],
        };
        engine.FieldConfidence["InvoiceId"] = 0.35;
        var cu = Processor.Process(new EngineResult("cu", engine, "", null, TimeSpan.Zero, ConfidenceCalibrated: false));
        Assert.DoesNotContain(cu.Issues, i => i.Code == "LOW_CONFIDENCE");
    }
}
