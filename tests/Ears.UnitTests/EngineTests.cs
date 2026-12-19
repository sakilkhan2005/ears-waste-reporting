using Ears.Application.Text;
using Ears.Application.Evaluation;
using Ears.Infrastructure.Engines;

namespace Ears.UnitTests;

public class EngineTests
{
    [Theory]
    [MemberData(nameof(GroundTruthTests.Files), MemberType = typeof(GroundTruthTests))]
    public async Task Test_pdfs_have_a_text_layer_containing_the_invoice_number(string file)
    {
        var truth = GroundTruth.Load(Path.Combine(TestPaths.GroundTruth, file));
        var result = await new LocalPdfTextEngine().AnalyzeAsync(await File.ReadAllBytesAsync(Path.Combine(TestPaths.Invoices, truth.File)));
        Assert.Contains(truth.Invoice.InvoiceNumber!, result.Text);
        Assert.Equal(truth.Invoice.PageCount, result.Invoice.PageCount);
    }

    [Theory]
    [InlineData("31/01/26", 2026, 1, 31)]
    [InlineData("10.09.26", 2026, 9, 10)]
    [InlineData("31 MAY 26", 2026, 5, 31)]
    [InlineData("31/08/2026", 2026, 8, 31)]
    [InlineData("4/08/2026", 2026, 8, 4)]
    public void Parses_australian_vendor_date_formats(string text, int y, int m, int d) =>
        Assert.Equal(new DateOnly(y, m, d), Parse.Date(text));

    [Theory]
    [InlineData("$1,128.56", 1128.56)]
    [InlineData(".453", 0.453)]
    [InlineData("AUD 1,381.38", 1381.38)]
    public void Parses_amounts(string text, decimal expected) => Assert.Equal(expected, Parse.Decimal(text));
}
