using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClosedXML.Excel;
using Ears.Api.Endpoints;
using Ears.Infrastructure.Reporting;

namespace Ears.IntegrationTests;

/// <summary>Step 7: monthly Excel workbook, closing (immutable snapshot), reopening and late invoices.</summary>
public class MonthlyCloseTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private static string[] AllInvoices => Directory.GetFiles(EarsApiFactory.InvoicesFolder, "*.pdf").OrderBy(f => f).ToArray();

    private static async Task<(EarsApiFactory Factory, HttpClient Admin, List<InvoiceSummaryDto> Invoices)> UploadAsync(Func<string, bool>? which = null)
    {
        var factory = new EarsApiFactory();
        var admin = factory.ClientAs();
        var files = AllInvoices.Where(f => which?.Invoke(Path.GetFileName(f)) ?? true).ToArray();
        Assert.Equal(HttpStatusCode.Accepted, (await admin.PostAsync("/api/documents", EarsApiFactory.Files(files))).StatusCode);
        await factory.RunQueueAsync();
        return (factory, admin, (await admin.GetFromJsonAsync<List<InvoiceSummaryDto>>("/api/invoices", Json))!);
    }

    private static async Task Approve(HttpClient client, InvoiceSummaryDto invoice, string? note = null) =>
        (await client.PostAsJsonAsync($"/api/invoices/{invoice.Id}/approve", new ApproveRequest(note))).EnsureSuccessStatusCode();

    private static async Task<string> Error(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString()!;

    private static XLWorkbook Open(byte[] bytes) => new(new MemoryStream(bytes));

    [Fact]
    public async Task Closing_saves_an_unchangeable_workbook_with_the_7_sheets_and_marks_each_activity()
    {
        var (factory, admin, invoices) = await UploadAsync();
        using var _ = factory;
        var summit = invoices.Single(i => i.VendorName!.StartsWith("Summit"));

        // not approved yet: closing is refused and says which invoice
        var refused = await admin.PostAsJsonAsync("/api/periods/CONTOSO/2025-04/close", new CloseRequest(null));
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains(summit.InvoiceNumber!, await Error(refused));

        // the draft shows it as awaiting approval and reports nothing yet
        using (var draft = Open(await admin.GetByteArrayAsync("/api/periods/CONTOSO/2025-04/workbook")))
        {
            Assert.Equal(MonthlyWorkbook.SheetNames, draft.Worksheets.Select(w => w.Name));
            Assert.Contains("DRAFT", draft.Worksheet("Monthly Summary").Cell(4, 2).GetString());
            Assert.Equal(3, draft.Worksheet("Exceptions").RowsUsed().Count(r => r.Cell(1).GetString() == "Awaiting approval"));
            Assert.Single(draft.Worksheet("Invoice Details").RowsUsed()); // header only
        }

        await Approve(admin, summit);
        var closed = await admin.PostAsJsonAsync("/api/periods/CONTOSO/2025-04/close", new CloseRequest("April sign-off"));
        closed.EnsureSuccessStatusCode();
        var snapshot = (await closed.Content.ReadFromJsonAsync<SnapshotDto>(Json))!;
        Assert.Equal((1, 2784m, 3, 1), (snapshot.Version, snapshot.TotalKg, snapshot.ActivityCount, snapshot.InvoiceCount));
        Assert.Equal("EARS_CONTOSO_2025-04_v1.xlsx", snapshot.FileName);
        Assert.True(snapshot.RulesDraft);

        var file = await admin.GetByteArrayAsync($"/api/snapshots/{snapshot.Id}/file");
        Assert.Equal(snapshot.Sha256, Convert.ToHexStringLower(SHA256.HashData(file)));
        Assert.Equal(file, await admin.GetByteArrayAsync("/api/periods/CONTOSO/2025-04/workbook")); // closed month serves the issued file

        using var wb = Open(file);
        Assert.Contains("Version 1", wb.Worksheet("Monthly Summary").Cell(4, 2).GetString());
        var details = wb.Worksheet("Invoice Details").RowsUsed().Skip(1).ToList();
        Assert.Equal(3, details.Count);
        Assert.Equal(2784m, details.Sum(r => r.Cell(10).GetValue<decimal>()));
        var calc = wb.Worksheet("Calculation Details").RowsUsed().Skip(1).First();
        Assert.Equal(("W003", 1000m), (calc.Cell(8).GetString(), calc.Cell(9).GetValue<decimal>()));
        var audit = wb.Worksheet("Audit References").RowsUsed().Skip(1).First();
        Assert.Equal(64, audit.Cell(5).GetString().Length); // PDF SHA-256
        Assert.Equal("CONTOSO 2025-04 v1", audit.Cell(14).GetString());

        var periods = (await admin.GetFromJsonAsync<List<PeriodSummary>>("/api/periods?company=CONTOSO", Json))!;
        Assert.Equal(("Closed", 1), periods.Single(p => p.Period == "2025-04") is var p ? (p.Status, p.Version) : default);
        var log = await admin.GetFromJsonAsync<List<JsonElement>>($"/api/invoices/{summit.Id}/audit", Json);
        Assert.Contains(log!, e => e.GetProperty("action").GetString() == "Approved");
    }

    [Fact]
    public async Task A_closed_month_is_locked_until_reopened_and_the_next_close_is_version_2()
    {
        var (factory, admin, invoices) = await UploadAsync();
        using var _ = factory;
        var harbourside = invoices.Single(i => i.VendorName!.StartsWith("Harbourside"));
        await Approve(admin, harbourside);
        var v1 = (await (await admin.PostAsJsonAsync("/api/periods/NORTHWIND/2026-09/close", new CloseRequest(null))).Content.ReadFromJsonAsync<SnapshotDto>(Json))!;
        var v1File = await admin.GetByteArrayAsync($"/api/snapshots/{v1.Id}/file");

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync($"/api/invoices/{harbourside.Id}/recalculate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/periods/NORTHWIND/2026-09/close", new CloseRequest(null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/periods/NORTHWIND/2026-09/reopen", new ReopenRequest(" "))).StatusCode);

        (await admin.PostAsJsonAsync("/api/periods/NORTHWIND/2026-09/reopen", new ReopenRequest("Weighbridge docket corrected"))).EnsureSuccessStatusCode();
        var period = (await admin.GetFromJsonAsync<List<PeriodSummary>>("/api/periods?company=NORTHWIND", Json))!.Single(p => p.Period == "2026-09");
        Assert.Equal(("Reopened", "Weighbridge docket corrected"), (period.Status, period.ReopenReason));

        var v2 = (await (await admin.PostAsJsonAsync("/api/periods/NORTHWIND/2026-09/close", new CloseRequest(null))).Content.ReadFromJsonAsync<SnapshotDto>(Json))!;
        Assert.Equal(2, v2.Version);
        var all = (await admin.GetFromJsonAsync<List<SnapshotDto>>("/api/periods/NORTHWIND/2026-09/snapshots", Json))!;
        Assert.Equal([2, 1], all.Select(s => s.Version));
        Assert.Equal(v1File, await admin.GetByteArrayAsync($"/api/snapshots/{v1.Id}/file")); // v1 never changes
    }

    [Fact]
    public async Task A_late_invoice_for_a_closed_month_goes_to_review_and_needs_the_month_reopened()
    {
        var (factory, admin, _) = await UploadAsync(f => !f.StartsWith("Harbourside"));
        using var __ = factory;

        var empty = (await (await admin.PostAsJsonAsync("/api/periods/NORTHWIND/2026-09/close", new CloseRequest("nothing this month"))).Content.ReadFromJsonAsync<SnapshotDto>(Json))!;
        Assert.Equal((1, 0m), (empty.Version, empty.TotalKg));

        var late = Path.Combine(EarsApiFactory.InvoicesFolder, "Harbourside_Energy_Recovery_Invoice_1257.pdf");
        await admin.PostAsync("/api/documents", EarsApiFactory.Files([late]));
        await factory.RunQueueAsync();
        var harbourside = (await admin.GetFromJsonAsync<List<InvoiceSummaryDto>>("/api/invoices", Json))!.Single(i => i.VendorName!.StartsWith("Harbourside"));
        Assert.Equal("NeedsReview", harbourside.Status);
        Assert.Contains(harbourside.ReviewReasons, r => r.Contains("late invoice") && r.Contains("2026-09"));

        var blocked = await admin.PostAsJsonAsync($"/api/invoices/{harbourside.Id}/approve", new ApproveRequest("late"));
        Assert.Contains("closed", await Error(blocked));

        (await admin.PostAsJsonAsync("/api/periods/NORTHWIND/2026-09/reopen", new ReopenRequest("Late Harbourside invoice"))).EnsureSuccessStatusCode();
        var recalculated = (await (await admin.PostAsync($"/api/invoices/{harbourside.Id}/recalculate", null)).Content.ReadFromJsonAsync<InvoiceSummaryDto>(Json))!;
        Assert.Equal("Ready", recalculated.Status);
        await Approve(admin, harbourside);
        var v2 = (await (await admin.PostAsJsonAsync("/api/periods/NORTHWIND/2026-09/close", new CloseRequest(null))).Content.ReadFromJsonAsync<SnapshotDto>(Json))!;
        Assert.Equal((2, 8250m), (v2.Version, v2.TotalKg));
    }

    [Fact]
    public async Task Only_report_approvers_close_and_each_company_sees_only_its_own_months()
    {
        var (factory, admin, invoices) = await UploadAsync();
        using var _ = factory;
        await Approve(admin, invoices.Single(i => i.VendorName!.StartsWith("Harbourside")));

        var reviewer = factory.ClientAs("Company.NORTHWIND,Invoice.Review");
        Assert.Equal(HttpStatusCode.Forbidden, (await reviewer.PostAsJsonAsync("/api/periods/NORTHWIND/2026-09/close", new CloseRequest(null))).StatusCode);

        var contosoApprover = factory.ClientAs("Company.CONTOSO,Invoice.Review,Report.Approve");
        var other = await contosoApprover.PostAsJsonAsync("/api/periods/NORTHWIND/2026-09/close", new CloseRequest(null));
        Assert.Equal(HttpStatusCode.BadRequest, other.StatusCode);
        Assert.Contains("access", await Error(other));
        Assert.All((await contosoApprover.GetFromJsonAsync<List<PeriodSummary>>("/api/periods", Json))!, p => Assert.Equal("CONTOSO", p.CompanyCode));
        Assert.Equal(HttpStatusCode.NotFound, (await contosoApprover.GetAsync("/api/periods/NORTHWIND/2026-09/workbook")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await contosoApprover.GetAsync("/api/group/2026-09/workbook")).StatusCode);

        var closed = (await (await admin.PostAsJsonAsync("/api/periods/NORTHWIND/2026-09/close", new CloseRequest(null))).Content.ReadFromJsonAsync<SnapshotDto>(Json))!;
        Assert.Equal(HttpStatusCode.NotFound, (await contosoApprover.GetAsync($"/api/snapshots/{closed.Id}/file")).StatusCode);
    }

    [Fact]
    public async Task The_group_workbook_covers_every_company_for_the_month()
    {
        var (factory, admin, invoices) = await UploadAsync();
        using var _ = factory;
        foreach (var i in invoices.Where(i => i.Status == "Ready")) await Approve(admin, i);

        using var wb = Open(await admin.GetByteArrayAsync("/api/group/2026-01/workbook"));
        Assert.Contains("Group", wb.Worksheet("Monthly Summary").Cell(2, 1).GetString());
        var companies = wb.Worksheet("Vendor Summary").RowsUsed().Skip(1).Select(r => r.Cell(1).GetString()).Distinct().ToList();
        Assert.Equal(["CONTOSO"], companies); // only NorthgateMedical has January 2026 service dates
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/group/2026-13/workbook")).StatusCode);
    }
}
