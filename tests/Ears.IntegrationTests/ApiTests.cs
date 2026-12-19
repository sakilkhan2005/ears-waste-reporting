using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ears.Api.Endpoints;

namespace Ears.IntegrationTests;

public class ApiTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private static string[] AllInvoices => Directory.GetFiles(EarsApiFactory.InvoicesFolder, "*.pdf").OrderBy(f => f).ToArray();
    private static string Pdf(string startsWith) => AllInvoices.Single(f => Path.GetFileName(f).StartsWith(startsWith));

    private static async Task<(EarsApiFactory Factory, HttpClient Admin, List<InvoiceSummaryDto> Invoices)> UploadAllAsync()
    {
        var factory = new EarsApiFactory();
        var admin = factory.ClientAs();
        var upload = await admin.PostAsync("/api/documents", EarsApiFactory.Files(AllInvoices));
        Assert.Equal(HttpStatusCode.Accepted, upload.StatusCode);
        Assert.Equal(7, await factory.RunQueueAsync());
        var invoices = await admin.GetFromJsonAsync<List<InvoiceSummaryDto>>("/api/invoices", Json);
        return (factory, admin, invoices!);
    }

    [Fact]
    public async Task Uploading_the_7_test_invoices_gives_6_ready_and_Riverbend_in_review()
    {
        var (factory, admin, invoices) = await UploadAllAsync();
        using var _ = factory;

        Assert.Equal(7, invoices.Count);
        Assert.Equal(6, invoices.Count(i => i.Status == "Ready"));
        var riverbend = Assert.Single(invoices, i => i.Status == "NeedsReview");
        Assert.Equal("Riverbend Waste", riverbend.VendorName);
        Assert.Null(riverbend.CompanyCode);
        Assert.All(invoices, i => Assert.Equal("VendorAdapter", i.Tier));

        var northgateMedical = invoices.Single(i => i.InvoiceNumber == "2452151");
        Assert.Equal("CONTOSO", northgateMedical.CompanyCode);
        Assert.Equal(163, northgateMedical.LineCount);
        Assert.Equal(56175.26m, northgateMedical.SubtotalExGst);

        var queue = await admin.GetFromJsonAsync<List<InvoiceSummaryDto>>("/api/review-queue", Json);
        Assert.Equal(riverbend.Id, Assert.Single(queue!).Id);

        var docs = await admin.GetFromJsonAsync<List<DocumentDto>>("/api/documents", Json);
        Assert.All(docs!, d => Assert.Equal("Extracted", d.Status));
        Assert.All(docs!, d => Assert.Equal("Succeeded", d.JobStatus));
    }

    [Fact]
    public async Task The_same_file_twice_is_not_processed_twice()
    {
        using var factory = new EarsApiFactory();
        var client = factory.ClientAs();
        await client.PostAsync("/api/documents", EarsApiFactory.Files([Pdf("Harbourside")]));
        var again = await client.PostAsync("/api/documents", EarsApiFactory.Files([Pdf("Harbourside")]));

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        var body = await again.Content.ReadFromJsonAsync<UploadResponse>(Json);
        Assert.True(Assert.Single(body!.Accepted).Duplicate);
        Assert.Equal(1, await factory.RunQueueAsync());
    }

    [Fact]
    public async Task A_CONTOSO_user_sees_only_CONTOSO_invoices()
    {
        var (factory, _, all) = await UploadAllAsync();
        using var __ = factory;
        var contoso = factory.ClientAs("Company.CONTOSO,Invoice.Upload", "contoso.user@local");

        var visible = await contoso.GetFromJsonAsync<List<InvoiceSummaryDto>>("/api/invoices", Json);
        Assert.Equal(3, visible!.Count); // BPR, Northgate Medical, Summit
        Assert.All(visible, i => Assert.Equal("CONTOSO", i.CompanyCode));

        var northwind = all.First(i => i.CompanyCode == "NORTHWIND");
        Assert.Equal(HttpStatusCode.NotFound, (await contoso.GetAsync($"/api/invoices/{northwind.Id}")).StatusCode);
        var undecided = all.Single(i => i.CompanyCode is null);
        Assert.Equal(HttpStatusCode.NotFound, (await contoso.GetAsync($"/api/invoices/{undecided.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await contoso.GetAsync("/api/review-queue")).StatusCode);
    }

    [Fact]
    public async Task A_reviewer_assigns_the_company_then_approves_and_it_is_audited()
    {
        var (factory, admin, invoices) = await UploadAllAsync();
        using var _ = factory;
        var riverbend = invoices.Single(i => i.Status == "NeedsReview");

        // a reviewer limited to NORTHWIND cannot see the undecided invoice
        var northwindReviewer = factory.ClientAs("Company.NORTHWIND,Invoice.Review");
        var denied = await northwindReviewer.PostAsJsonAsync($"/api/invoices/{riverbend.Id}/assign-company", new AssignCompanyRequest("NORTHWIND", null));
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);

        var assigned = await admin.PostAsJsonAsync($"/api/invoices/{riverbend.Id}/assign-company",
            new AssignCompanyRequest("CONTOSO", "Site is the CONTOSO Southvale depot"));
        assigned.EnsureSuccessStatusCode();
        // the company is decided, but SIZE1 bins have no approved weight, so it stays in review for that reason only
        var afterAssign = (await assigned.Content.ReadFromJsonAsync<InvoiceSummaryDto>(Json))!;
        Assert.Equal("NeedsReview", afterAssign.Status);
        Assert.All(afterAssign.ReviewReasons, r => Assert.StartsWith("Calculation:", r));

        var noNote = await admin.PostAsJsonAsync($"/api/invoices/{riverbend.Id}/approve", new ApproveRequest(null));
        Assert.Equal(HttpStatusCode.BadRequest, noNote.StatusCode);
        var approved = await admin.PostAsJsonAsync($"/api/invoices/{riverbend.Id}/approve", new ApproveRequest("Bin weight for SIZE1 to be confirmed with Riverbend"));
        approved.EnsureSuccessStatusCode();
        Assert.Equal("Approved", (await approved.Content.ReadFromJsonAsync<InvoiceSummaryDto>(Json))!.Status);

        var audit = await admin.GetFromJsonAsync<List<JsonElement>>($"/api/invoices/{riverbend.Id}/audit", Json);
        var actions = audit!.Select(a => a.GetProperty("action").GetString()).ToList();
        Assert.Equal(["Uploaded", "Extracted", "CompanyAssigned", "Approved"], actions);

        // now visible to CONTOSO users
        var contoso = factory.ClientAs("Company.CONTOSO");
        Assert.Equal(HttpStatusCode.OK, (await contoso.GetAsync($"/api/invoices/{riverbend.Id}")).StatusCode);
    }

    [Fact]
    public async Task An_invoice_without_a_company_cannot_be_approved()
    {
        var (factory, admin, invoices) = await UploadAllAsync();
        using var _ = factory;
        var riverbend = invoices.Single(i => i.Status == "NeedsReview");
        var response = await admin.PostAsJsonAsync($"/api/invoices/{riverbend.Id}/approve", new ApproveRequest("ok"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Non_pdf_files_are_rejected()
    {
        using var factory = new EarsApiFactory();
        var form = new MultipartFormDataContent { { new ByteArrayContent("hello"u8.ToArray()), "files", "notes.txt" } };
        var response = await factory.ClientAs().PostAsync("/api/documents", form);
        var body = await response.Content.ReadFromJsonAsync<UploadResponse>(Json);
        Assert.Empty(body!.Accepted);
        Assert.Equal("Only PDF files can be uploaded.", Assert.Single(body.Rejected).Error);
    }

    [Fact]
    public async Task A_failing_extraction_is_retried_then_marked_failed()
    {
        using var factory = new EarsApiFactory();
        var client = factory.ClientAs();
        // a valid PDF header the replay engine does not know: every engine attempt fails
        var form = new MultipartFormDataContent { { new ByteArrayContent("%PDF-1.4\n% unknown\n%%EOF"u8.ToArray()), "files", "unknown.pdf" } };
        (await client.PostAsync("/api/documents", form)).EnsureSuccessStatusCode();

        Assert.Equal(3, await factory.RunQueueAsync()); // 3 attempts, retry delay 0 in tests
        var doc = Assert.Single((await client.GetFromJsonAsync<List<DocumentDto>>("/api/documents", Json))!);
        Assert.Equal("Failed", doc.Status);
        Assert.Equal("Failed", doc.JobStatus);
        Assert.Equal(3, doc.Attempts);
        Assert.Contains("All extraction engines failed", doc.Error);
    }

    [Fact]
    public async Task A_user_with_several_companies_must_choose_one_when_uploading()
    {
        using var factory = new EarsApiFactory();
        var user = factory.ClientAs("Company.CONTOSO,Company.NORTHWIND,Invoice.Upload");
        Assert.Equal(HttpStatusCode.BadRequest, (await user.PostAsync("/api/documents", EarsApiFactory.Files([Pdf("Summit")]))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.PostAsync("/api/documents", EarsApiFactory.Files([Pdf("Summit")], "FABRIKAM"))).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await user.PostAsync("/api/documents", EarsApiFactory.Files([Pdf("Summit")], "CONTOSO"))).StatusCode);
    }
}

public class TestIsolationTests
{
    [Fact]
    public void Tests_never_call_Azure_even_when_Azure_keys_are_set_in_the_shell()
    {
        Environment.SetEnvironmentVariable("EARS_ContentUnderstanding__Endpoint", "https://example-not-called.services.ai.azure.com/");
        Environment.SetEnvironmentVariable("EARS_DocumentIntelligence__Endpoint", "https://example-not-called.cognitiveservices.azure.com/");
        try
        {
            using var factory = new EarsApiFactory();
            var chain = factory.Services.GetRequiredService<Ears.Infrastructure.Engines.EngineChain>();
            Assert.StartsWith("Replay", Assert.Single(chain.Engines).Name);
        }
        finally
        {
            Environment.SetEnvironmentVariable("EARS_ContentUnderstanding__Endpoint", null);
            Environment.SetEnvironmentVariable("EARS_DocumentIntelligence__Endpoint", null);
        }
    }
}
