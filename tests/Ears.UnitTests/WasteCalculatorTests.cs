using Ears.Application.Abstractions;
using Ears.Application.Adapters;
using Ears.Application.Calculation;
using Ears.Application.Companies;
using Ears.Application.Processing;
using Ears.Application.Validation;
using Ears.Domain.Invoices;
using Ears.Infrastructure.Configuration;
using Ears.Infrastructure.Engines;

namespace Ears.UnitTests;

/// <summary>The kg calculation on the 7 recorded test invoices, with the rules in config/calculation-rules.json.</summary>
public class WasteCalculatorTests
{
    private static readonly CalculationRules Rules = CalculationRules.Load(Path.Combine(TestPaths.Root, "config", "calculation-rules.json"));
    private static readonly WasteCalculator Calculator = new(Rules);
    private static readonly RecordedEngine Recorded = new(TestPaths.RecordedContentUnderstanding);
    private static readonly InvoiceProcessor Processor = CreateProcessor();

    private static InvoiceProcessor CreateProcessor()
    {
        var d = CompanyDirectory.Load(TestPaths.Companies);
        return new InvoiceProcessor(VendorAdapters.All(), new CompanyResolver(d.Companies, d.VendorAccounts), new InvoiceValidator());
    }

    private static InvoiceCalculation Run(string name)
    {
        var invoice = Processor.Process(Recorded.Load(name + ".pdf")).Invoice;
        return Calculator.Calculate(invoice.VendorName, invoice.Lines);
    }

    private static decimal Kg(InvoiceCalculation r, string stream, string method) =>
        r.Lines.Where(l => l.IsActivity && l.WasteStreamId == stream && l.Method == method).Sum(l => l.QuantityKg ?? 0);

    [Fact]
    public void Rules_file_is_versioned_and_marked_draft_until_approved()
    {
        Assert.False(string.IsNullOrWhiteSpace(Rules.Version));
        Assert.True(Rules.IsDraft);
        Assert.Equal("kg", Rules.ReportingUnit);
        Assert.Equal(110, Rules.FindBin("1100G")!.KgPerBin);
        Assert.Equal(3000, Rules.FindBin("30m3")!.KgPerBin);
        Assert.Null(Rules.FindBin("SIZE1"));
    }

    [Theory]
    [InlineData("BPR_Recycling_Invoice_INV0211044", 785, 5)]
    [InlineData("Northgate_Medical_Invoice_2452151", 31482.6, 93)]
    [InlineData("Northgate_Invoice_12920483", 138000, 21)]
    [InlineData("Voltcycle_Invoice_121227", 744, 2)]
    [InlineData("Harbourside_Energy_Recovery_Invoice_1257", 8250, 1)]
    [InlineData("Summit_Thermal_Solutions_Invoice_STS_APRIL_2025_LAKESIDE", 2784, 3)]
    public void Each_invoice_gives_the_expected_kg_with_no_problems(string name, double totalKg, int activities)
    {
        var r = Run(name);
        Assert.Empty(r.Problems);
        Assert.Equal((decimal)totalKg, r.TotalKg);
        Assert.Equal(activities, r.Lines.Count(l => l.IsActivity));
        Assert.All(r.Lines.Where(l => l.IsActivity), l => Assert.NotNull(l.WasteStreamId));
    }

    [Fact]
    public void NorthgateMedical_uses_weighed_kg_and_excludes_charges()
    {
        var r = Run("Northgate_Medical_Invoice_2452151");
        Assert.Equal(28519.9m, Kg(r, "CLINICAL", Methods.DirectKg));
        Assert.Equal(2327.4m, Kg(r, "CYTOTOXIC", Methods.DirectKg));
        Assert.Equal(334.3m, Kg(r, "PHARMA", Methods.DirectKg));
        Assert.Equal(13m, Kg(r, "ANATOMICAL", Methods.DirectKg));
        Assert.Equal(288m, Kg(r, "CLINICAL", Methods.BinBased)); // 12 × 240L × 24 kg
        Assert.Equal(70, r.Lines.Count(l => l.Method == Methods.NonActivity));
        Assert.All(r.Lines.Where(l => !l.IsActivity), l => Assert.Null(l.QuantityKg));
    }

    [Fact]
    public void Tonnes_are_converted_to_kg()
    {
        var summit = Run("Summit_Thermal_Solutions_Invoice_STS_APRIL_2025_LAKESIDE");
        Assert.Equal(453m, Kg(summit, "PHARMA", Methods.DirectTonnes));
        Assert.Equal(1612m, Kg(summit, "CYTOTOXIC", Methods.DirectTonnes));
        Assert.Equal(719m, Kg(summit, "ANATOMICAL", Methods.DirectTonnes));
        var harbourside = Assert.Single(Run("Harbourside_Energy_Recovery_Invoice_1257").Lines);
        Assert.Equal(("GENERAL_EFW", "Energy recovery", 8250m), (harbourside.WasteStreamId, harbourside.Treatment, harbourside.QuantityKg!.Value));
        Assert.False(harbourside.IsEstimate);
    }

    [Fact]
    public void Bin_based_lines_are_estimates_using_the_approved_bin_weight()
    {
        var bpr = Run("BPR_Recycling_Invoice_INV0211044");
        Assert.Equal(15m, Kg(bpr, "PLASTIC", Methods.BinBased));    // 3 bags × 5 kg (placeholder)
        Assert.Equal(770m, Kg(bpr, "CARDBOARD", Methods.BinBased)); // 1100G bins × 110 kg
        Assert.All(bpr.Lines.Where(l => l.IsActivity), l => Assert.True(l.IsEstimate));
        Assert.All(bpr.Lines.Where(l => l.IsActivity), l => Assert.Contains(Rules.Version, l.Basis));
    }

    [Fact]
    public void Riverbend_has_no_approved_bin_weight_so_every_line_is_a_problem()
    {
        var r = Run("Riverbend_Waste_Invoice_670004");
        Assert.Equal(6, r.Problems.Count());
        Assert.All(r.Lines, l => Assert.Null(l.QuantityKg));
        Assert.All(r.Problems, p => Assert.Contains("SIZE1", p));
    }

    [Fact]
    public void Weighed_kg_wins_over_bins_and_credits_are_negative()
    {
        var line = new InvoiceLine { LineNo = 1, Description = "Clinical waste 240L", Quantity = 2, BinSize = "240L", WeightKg = 31.5m, AmountExGst = -40 };
        var r = Calculator.CalculateLine(null, line);
        Assert.Equal((Methods.DirectKg, -31.5m, false), (r.Method, r.QuantityKg!.Value, r.IsEstimate));
    }

    [Fact]
    public void Levies_and_charges_are_excluded_and_unknown_waste_types_are_problems()
    {
        Assert.Equal(Methods.LandfillLevy, Calculator.CalculateLine(null, new InvoiceLine { LineNo = 1, Description = "WA Landfill Levy", Quantity = 2, Uom = "t" }).Method);
        Assert.Equal(Methods.NonActivity, Calculator.CalculateLine(null, new InvoiceLine { LineNo = 2, Description = "Fuel levy", LineType = LineType.Charge }).Method);

        var unknown = Calculator.CalculateLine(null, new InvoiceLine { LineNo = 3, Description = "Mystery stream", WeightKg = 10 });
        Assert.Equal(10m, unknown.QuantityKg);
        Assert.Contains("No waste stream rule", unknown.Problem);

        var nothing = Calculator.CalculateLine(null, new InvoiceLine { LineNo = 4, Description = "General waste collection" });
        Assert.Null(nothing.QuantityKg);
        Assert.Contains("cannot be calculated", nothing.Problem);
    }

    [Fact]
    public void Vendor_specific_stream_rules_apply_only_to_that_vendor()
    {
        var line = new InvoiceLine { LineNo = 1, Description = "Waste disposal", Quantity = 1, Uom = "t" };
        Assert.Equal("GENERAL_EFW", Calculator.CalculateLine("Harbourside Energy Recovery", line).WasteStreamId);
        Assert.Null(Calculator.CalculateLine("Someone Else", line).WasteStreamId);
    }
}
