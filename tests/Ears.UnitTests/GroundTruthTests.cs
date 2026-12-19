using Ears.Application.Evaluation;
using Ears.Application.Validation;

namespace Ears.UnitTests;

public class GroundTruthTests
{
    public static TheoryData<string> Files() => new(Directory.GetFiles(TestPaths.GroundTruth, "*.json").Select(Path.GetFileName)!);

    [Theory]
    [MemberData(nameof(Files))]
    public void Ground_truth_lines_reconcile_to_the_printed_subtotal(string file)
    {
        var truth = GroundTruth.Load(Path.Combine(TestPaths.GroundTruth, file));
        var issues = new InvoiceValidator().Validate(truth.Invoice);
        Assert.DoesNotContain(issues, i => i.Code is "TOTAL_MISMATCH" or "GST_MISMATCH" or "MISSING_FIELD");
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void Every_ground_truth_has_its_test_pdf(string file)
    {
        var truth = GroundTruth.Load(Path.Combine(TestPaths.GroundTruth, file));
        Assert.True(File.Exists(Path.Combine(TestPaths.Invoices, truth.File)), truth.File);
    }

    [Fact]
    public void Northgate_Medical_has_all_163_lines_over_5_pages()
    {
        var truth = GroundTruth.Load(Path.Combine(TestPaths.GroundTruth, "Northgate_Medical_Invoice_2452151.json"));
        Assert.Equal(163, truth.Invoice.Lines.Count);
        Assert.Equal(5, truth.Invoice.Lines.Max(l => l.Page));
        Assert.Equal(56175.26m, truth.Invoice.Lines.Sum(l => l.AmountExGst ?? 0));
    }
}
