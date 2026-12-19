using Ears.Application.Companies;
using Ears.Application.Evaluation;
using Ears.Domain.Companies;
using Ears.Domain.Invoices;
using Ears.Infrastructure.Configuration;

namespace Ears.UnitTests;

public class CompanyResolverTests
{
    private static readonly CompanyResolver Resolver = Create();

    private static CompanyResolver Create()
    {
        var d = CompanyDirectory.Load(TestPaths.Companies);
        return new CompanyResolver(d.Companies, d.VendorAccounts);
    }

    [Theory]
    [InlineData("Northgate_Medical_Invoice_2452151.json", "CONTOSO", CompanyMatchMethod.VendorAccount)]
    [InlineData("Voltcycle_Invoice_121227.json", "NORTHWIND", CompanyMatchMethod.VendorAccount)]
    [InlineData("Northgate_Invoice_12920483.json", "NORTHWIND", CompanyMatchMethod.VendorAccount)]
    [InlineData("BPR_Recycling_Invoice_INV0211044.json", "CONTOSO", CompanyMatchMethod.VendorAccount)]
    [InlineData("Harbourside_Energy_Recovery_Invoice_1257.json", "NORTHWIND", CompanyMatchMethod.Abn)]
    [InlineData("Summit_Thermal_Solutions_Invoice_STS_APRIL_2025_LAKESIDE.json", "CONTOSO", CompanyMatchMethod.NameAlias)]
    public void Resolves_the_company_of_each_test_invoice(string file, string company, CompanyMatchMethod method)
    {
        var match = Resolver.Resolve(GroundTruth.Load(Path.Combine(TestPaths.GroundTruth, file)).Invoice);
        Assert.Equal(company, match.CompanyCode);
        Assert.Equal(method, match.Method);
    }

    [Fact]
    public void Riverbend_invoice_naming_two_companies_is_not_guessed()
    {
        var match = Resolver.Resolve(GroundTruth.Load(Path.Combine(TestPaths.GroundTruth, "Riverbend_Waste_Invoice_670004.json")).Invoice);
        Assert.False(match.IsResolved);
        Assert.Equal(CompanyMatchMethod.Ambiguous, match.Method);
    }

    [Theory]
    [InlineData("FABRIKAM Pty Ltd", "FABRIKAM")]
    [InlineData("CONTOSO HEALTHCARE SOLUTIONS", "CONTOSO")]
    [InlineData("Northwind Shredding Pty Ltd", "NORTHWIND")]
    public void Matches_bill_to_aliases(string billTo, string expected) =>
        Assert.Equal(expected, Resolver.Resolve(new StandardInvoice { BillToName = billTo }).CompanyCode);

    [Theory]
    [InlineData("Fisher Waste Pty Ltd")]   // "FABRIKAM" must match as a word, not inside "Fisher"
    [InlineData("Acme Hospital")]
    public void Does_not_match_unknown_names(string billTo) =>
        Assert.False(Resolver.Resolve(new StandardInvoice { BillToName = billTo }).IsResolved);
}

public class CompanyCrossCheckTests
{
    private static readonly CompanyResolver Resolver = Create();

    private static CompanyResolver Create()
    {
        var d = CompanyDirectory.Load(TestPaths.Companies);
        return new CompanyResolver(d.Companies, d.VendorAccounts);
    }

    [Fact]
    public void A_name_match_becomes_ambiguous_when_the_document_names_another_company()
    {
        // What Content Understanding returned for Riverbend Waste: bill-to cut down to CONTOSO only.
        var invoice = new StandardInvoice { VendorName = "RIVERBEND WASTE", BillToName = "CONTOSO HEALTH PTY LTD" };
        var text = File.ReadAllText(Path.Combine(TestPaths.RecordedContentUnderstanding, "Riverbend_Waste_Invoice_670004.pdf.md"));
        Assert.Equal("CONTOSO", Resolver.Resolve(invoice).CompanyCode);
        var match = Resolver.Resolve(invoice, text);
        Assert.Equal(CompanyMatchMethod.Ambiguous, match.Method);
        Assert.Contains("NORTHWIND", match.Reason);
    }

    [Theory]
    [InlineData("Summit_Thermal_Solutions_Invoice_STS_APRIL_2025_LAKESIDE", "Contoso Health Solutions", "CONTOSO")]
    [InlineData("Harbourside_Energy_Recovery_Invoice_1257", "Northwind Shredding Pty Ltd", "NORTHWIND")]
    public void Single_company_documents_stay_resolved(string file, string billTo, string company)
    {
        var text = File.ReadAllText(Path.Combine(TestPaths.RecordedContentUnderstanding, file + ".pdf.md"));
        Assert.Equal(company, Resolver.Resolve(new StandardInvoice { BillToName = billTo }, text).CompanyCode);
    }
}
