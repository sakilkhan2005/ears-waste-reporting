using Ears.Application.Text;

namespace Ears.UnitTests;

public class MarkdownDocumentTests
{
    private const string Sample = """
        # Tax Invoice

        Invoice No.:
        INV001

        <table>
        <tr><th>Date</th><th>Description</th><th>Amount</th></tr>
        <tr><td colspan="3">SITE A</td></tr>
        <tr><td>01/05/2026</td><td>3.00 x Clear 30M Bin</td><td>$750.00</td></tr>
        </table>

        <!-- PageBreak -->

        <table>
        <tr><td>Subtotal :</td><td>750.00</td></tr>
        <tr><td>Total GST :<br>Total amount :</td><td>75.00<br>825.00</td></tr>
        <tr><td>Invoice Amount:</td><td>AUD</td><td>750.00</td></tr>
        </table>
        """;

    private static readonly MarkdownDocument Doc = MarkdownDocument.Parse(Sample);

    [Fact]
    public void Reads_tables_with_header_colspan_and_page()
    {
        Assert.Equal(2, Doc.Tables.Count);
        var lines = Doc.TablesWithColumns("Description", "Amount").Single();
        Assert.Equal(1, lines.Page);
        Assert.Equal(3, lines.Rows[1].Cells.Count); // colspan expanded
        Assert.Equal("3.00 x Clear 30M Bin", lines.Rows[2][lines.Column("Description")]);
        Assert.Equal(2, Doc.Tables[1].Page);
    }

    [Fact]
    public void Finds_labelled_values_in_lines_and_tables()
    {
        Assert.Equal("INV001", Doc.Value("Invoice No"));
        Assert.Equal(750.00m, Doc.Money("Subtotal"));
        Assert.Equal(75.00m, Doc.Money("Total GST"));     // first line of a two-line cell
        Assert.Equal(825.00m, Doc.Money("Total amount")); // second line of the same cell
        Assert.Equal(750.00m, Doc.Money("Invoice Amount")); // skips the AUD cell
    }

    [Fact]
    public void Money_ignores_values_that_are_not_amounts()
    {
        var doc = MarkdownDocument.Parse("<table><tr><td>Total</td><td>GST :</td></tr><tr><td>Total</td><td>$12.50</td></tr></table>");
        Assert.Equal(12.50m, doc.Money("Total"));
    }

    [Theory]
    [InlineData("$1,025.96", 1025.96)]
    [InlineData("AUD 1,381.38", 1381.38)]
    [InlineData(".453", 0.453)]
    [InlineData("(12.50)", -12.50)]
    public void Parses_strict_amounts(string text, decimal expected) => Assert.Equal(expected, Parse.Amount(text));

    [Theory]
    [InlineData("14 Days from Invoice Date")]
    [InlineData("GST :")]
    [InlineData("")]
    public void Rejects_text_that_is_not_an_amount(string text) => Assert.Null(Parse.Amount(text));
}
