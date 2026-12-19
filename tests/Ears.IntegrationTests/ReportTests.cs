using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ears.Api.Endpoints;

namespace Ears.IntegrationTests;

/// <summary>Step 5: kg per invoice line, and the waste report by company, month, waste stream and treatment.</summary>
public class ReportTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    // kg on the 6 invoices that are Ready (Riverbend is in review: no approved weight for SIZE1 bins)
    private const decimal ReadyKg = 785m + 31482.6m + 138000m + 744m + 8250m + 2784m;

    private static async Task<(EarsApiFactory Factory, HttpClient Admin, List<InvoiceSummaryDto> Invoices)> UploadAllAsync()
    {
        var factory = new EarsApiFactory();
        var admin = factory.ClientAs();
        var files = Directory.GetFiles(EarsApiFactory.InvoicesFolder, "*.pdf").OrderBy(f => f).ToArray();
        Assert.Equal(HttpStatusCode.Accepted, (await admin.PostAsync("/api/documents", EarsApiFactory.Files(files))).StatusCode);
        Assert.Equal(7, await factory.RunQueueAsync());
        return (factory, admin, (await admin.GetFromJsonAsync<List<InvoiceSummaryDto>>("/api/invoices", Json))!);
    }

    [Fact]
    public async Task Every_northgateMedical_service_line_becomes_an_activity_in_kg()
    {
        var (factory, admin, invoices) = await UploadAllAsync();
        using var _ = factory;
        var northgateMedical = invoices.Single(i => i.InvoiceNumber == "2452151");
        var activities = (await admin.GetFromJsonAsync<List<ActivityDto>>($"/api/invoices/{northgateMedical.Id}/activities", Json))!;
        Assert.Equal(93, activities.Count);
        Assert.Equal(31482.6m, activities.Sum(a => a.QuantityKg ?? 0));
        Assert.All(activities, a => Assert.Null(a.Problem));
        Assert.All(activities, a => Assert.Matches(@"^\d{4}-\d{2}$", a.Period));
    }

    [Fact]
    public async Task The_report_sums_ready_invoices_and_shows_review_separately()
    {
        var (factory, admin, invoices) = await UploadAllAsync();
        using var _ = factory;
        var report = (await admin.GetFromJsonAsync<WasteReport>("/api/reports/waste", Json))!;

        Assert.Equal("kg", report.Unit);
        Assert.True(report.RulesDraft);
        Assert.Equal(ReadyKg, report.TotalKg);
        Assert.Equal(1, report.PendingReviewInvoices); // Riverbend
        Assert.Equal(6, report.UncalculatedActivities);
        Assert.Equal(0m, report.PendingReviewKg);
        Assert.Equal(new[] { "CONTOSO", "NORTHWIND" }, report.Rows.Select(r => r.CompanyCode).Distinct().Order());
        var harbourside = Assert.Single(report.Rows, r => r.Treatment == "Energy recovery");
        Assert.Equal(8250m, harbourside.QuantityKg);
        Assert.Equal(0m, harbourside.EstimatedKg);
    }

    [Fact]
    public async Task A_company_user_only_sees_their_own_kg()
    {
        var (factory, admin, _) = await UploadAllAsync();
        using var __ = factory;
        var all = (await admin.GetFromJsonAsync<WasteReport>("/api/reports/waste", Json))!;
        var contoso = (await factory.ClientAs("Company.CONTOSO").GetFromJsonAsync<WasteReport>("/api/reports/waste", Json))!;
        Assert.All(contoso.Rows, r => Assert.Equal("CONTOSO", r.CompanyCode));
        Assert.Equal(all.Rows.Where(r => r.CompanyCode == "CONTOSO").Sum(r => r.QuantityKg), contoso.TotalKg);
        var asked = (await factory.ClientAs("Company.CONTOSO").GetFromJsonAsync<WasteReport>("/api/reports/waste?company=NORTHWIND", Json))!;
        Assert.Empty(asked.Rows);
    }

    [Fact]
    public async Task The_report_filters_by_month_and_downloads_as_csv()
    {
        var (factory, admin, _) = await UploadAllAsync();
        using var __ = factory;
        var all = (await admin.GetFromJsonAsync<WasteReport>("/api/reports/waste", Json))!;
        var month = all.Rows.Select(r => r.Period).Order().First();
        var one = (await admin.GetFromJsonAsync<WasteReport>($"/api/reports/waste?from={month}&to={month}", Json))!;
        Assert.All(one.Rows, r => Assert.Equal(month, r.Period));
        Assert.Equal(all.Rows.Where(r => r.Period == month).Sum(r => r.QuantityKg), one.TotalKg);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/reports/waste?from=2025-13")).StatusCode);

        var csv = await admin.GetAsync("/api/reports/waste?format=csv");
        Assert.Equal("text/csv", csv.Content.Headers.ContentType!.MediaType);
        var lines = (await csv.Content.ReadAsStringAsync()).TrimEnd().Split('\n');
        Assert.StartsWith("Company,Period,WasteStreamId", lines[0]);
        Assert.Equal(all.Rows.Count + 1, lines.Length);
        Assert.All(lines.Skip(1), l => Assert.EndsWith("DRAFT", l.TrimEnd('\r')));
    }

    [Fact]
    public async Task Approved_invoices_are_locked_and_recalculation_needs_the_reviewer_role()
    {
        var (factory, admin, invoices) = await UploadAllAsync();
        using var _ = factory;
        var harbourside = invoices.Single(i => i.VendorName!.StartsWith("Harbourside"));

        var uploader = factory.ClientAs("Company.All,Invoice.Upload");
        Assert.Equal(HttpStatusCode.Forbidden, (await uploader.PostAsync($"/api/invoices/{harbourside.Id}/recalculate", null)).StatusCode);

        var again = await admin.PostAsync($"/api/invoices/{harbourside.Id}/recalculate", null);
        again.EnsureSuccessStatusCode();
        Assert.Equal("Ready", (await again.Content.ReadFromJsonAsync<InvoiceSummaryDto>(Json))!.Status);
        Assert.Single((await admin.GetFromJsonAsync<List<ActivityDto>>($"/api/invoices/{harbourside.Id}/activities", Json))!);

        (await admin.PostAsJsonAsync($"/api/invoices/{harbourside.Id}/approve", new ApproveRequest(null))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync($"/api/invoices/{harbourside.Id}/recalculate", null)).StatusCode);
    }

    [Fact]
    public async Task An_invoice_approved_without_kg_is_flagged_in_the_report()
    {
        var (factory, admin, invoices) = await UploadAllAsync();
        using var _ = factory;
        var riverbend = invoices.Single(i => i.Status == "NeedsReview");
        (await admin.PostAsJsonAsync($"/api/invoices/{riverbend.Id}/assign-company", new AssignCompanyRequest("CONTOSO", null))).EnsureSuccessStatusCode();
        (await admin.PostAsJsonAsync($"/api/invoices/{riverbend.Id}/approve", new ApproveRequest("weight to follow"))).EnsureSuccessStatusCode();

        var report = (await admin.GetFromJsonAsync<WasteReport>("/api/reports/waste", Json))!;
        Assert.Equal(ReadyKg, report.TotalKg);
        Assert.Equal(0, report.PendingReviewInvoices);
        var row = Assert.Single(report.Rows, r => r.UncalculatedActivities > 0);
        Assert.Equal(("CONTOSO", 6, 0m), (row.CompanyCode, row.UncalculatedActivities, row.QuantityKg));
    }

    [Fact]
    public async Task Unknown_api_paths_are_404_not_the_web_page()
    {
        using var factory = new EarsApiFactory();
        Assert.Equal(HttpStatusCode.NotFound, (await factory.ClientAs().GetAsync("/api/no-such-thing")).StatusCode);
    }

    [Fact]
    public async Task Rejected_invoices_drop_out_of_the_report()
    {
        var (factory, admin, invoices) = await UploadAllAsync();
        using var _ = factory;
        var harbourside = invoices.Single(i => i.VendorName!.StartsWith("Harbourside"));
        (await admin.PostAsJsonAsync($"/api/invoices/{harbourside.Id}/reject", new RejectRequest("test"))).EnsureSuccessStatusCode();
        var report = (await admin.GetFromJsonAsync<WasteReport>("/api/reports/waste", Json))!;
        Assert.Equal(ReadyKg - 8250m, report.TotalKg);
    }
}
