using Ears.Api.Security;
using Ears.Domain.Processing;
using Ears.Infrastructure.Jobs;
using Ears.Infrastructure.Persistence;
using Ears.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Ears.Api.Endpoints;

public static class EarsEndpoints
{
    public static void MapEarsEndpoints(this WebApplication app)
    {
        app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
        // readiness: the database answers (used by App Service health check and the deployment smoke test)
        app.MapGet("/health/ready", async (EarsDbContext db, CancellationToken ct) =>
            await db.Database.CanConnectAsync(ct) ? Results.Ok(new { status = "ready" }) : Results.Problem("Database unavailable", statusCode: 503))
            .AllowAnonymous();

        // Public sign-in settings for the screens (no secrets: tenant, client ID and scope are public by design).
        app.MapGet("/api/auth-config", (AuthOptions auth) => auth.IsDevelopment
            ? Results.Ok(new { mode = "Development" })
            : Results.Ok(new { mode = "EntraId", clientId = auth.ClientId, authority = auth.Authority.Replace("/v2.0", ""), scopes = new[] { auth.Scope } }))
            .AllowAnonymous();

        var api = app.MapGroup("/api").RequireAuthorization();

        api.MapGet("/me", (ScopedCompanyAccess access, HttpContext http) => Results.Ok(new
        {
            user = access.UserName,
            allCompanies = access.AllCompanies,
            companies = access.Companies,
            canUpload = http.User.IsInRole(EarsRoles.Upload) || http.User.IsInRole(EarsRoles.Review),
            canReview = http.User.IsInRole(EarsRoles.Review),
            canApproveReports = http.User.IsInRole(EarsRoles.ApproveReport),
        }));

        api.MapGet("/companies", async (EarsDbContext db, ScopedCompanyAccess access) =>
            (await db.Companies.AsNoTracking().OrderBy(c => c.Code).ToListAsync())
                .Where(c => access.CanAccess(c.Code))
                .Select(c => new { c.Code, c.LegalName, c.Abn }));

        // ---- documents ----

        api.MapPost("/documents", UploadAsync).RequireAuthorization("Upload").RequireRateLimiting("upload").DisableAntiforgery();

        api.MapGet("/documents", async (EarsDbContext db, string? status) =>
        {
            var query = db.Documents.AsNoTracking();
            if (Enum.TryParse<DocumentStatus>(status, true, out var s)) query = query.Where(d => d.Status == s);
            var docs = await query.OrderByDescending(d => d.UploadedAt).Take(500).ToListAsync();
            return await ToDtos(db, docs);
        });

        api.MapGet("/documents/{id:guid}", async (Guid id, EarsDbContext db) =>
            await db.Documents.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id) is { } doc
                ? Results.Ok((await ToDtos(db, [doc]))[0])
                : Results.NotFound());

        api.MapGet("/documents/{id:guid}/file", async (Guid id, EarsDbContext db, IDocumentStore store) =>
            await db.Documents.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id) is { } doc
                ? Results.File(await store.ReadAsync(doc.BlobPath), "application/pdf", doc.FileName)
                : Results.NotFound());

        // ---- invoices ----

        api.MapGet("/invoices", async (EarsDbContext db, string? status, string? company) =>
        {
            var query = db.Invoices.AsNoTracking();
            if (Enum.TryParse<InvoiceStatus>(status, true, out var s)) query = query.Where(i => i.Status == s);
            if (!string.IsNullOrWhiteSpace(company)) query = query.Where(i => i.CompanyCode == company.ToUpper());
            return await Summaries(query.OrderByDescending(i => i.ExtractedAt).Take(500));
        });

        api.MapGet("/review-queue", async (EarsDbContext db) =>
            await Summaries(db.Invoices.AsNoTracking().Where(i => i.Status == InvoiceStatus.NeedsReview).OrderBy(i => i.ExtractedAt)))
            .RequireAuthorization("Review");

        api.MapGet("/invoices/{id:guid}", async (Guid id, EarsDbContext db) =>
            await db.Invoices.AsNoTracking().Include(i => i.Lines.OrderBy(l => l.LineNo)).FirstOrDefaultAsync(i => i.Id == id) is { } invoice
                ? Results.Ok(invoice)
                : Results.NotFound());

        api.MapGet("/invoices/{id:guid}/audit", async (Guid id, EarsDbContext db) =>
        {
            var invoice = await db.Invoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id);
            if (invoice is null) return Results.NotFound();
            var events = await db.AuditEvents.AsNoTracking()
                .Where(a => a.EntityId == id || a.EntityId == invoice.DocumentId).OrderBy(a => a.Id).ToListAsync();
            return Results.Ok(events);
        });

        api.MapReportEndpoints();
        api.MapMonthlyEndpoints();

        var review = api.MapGroup("/invoices/{id:guid}").RequireAuthorization("Review");
        review.MapPost("/assign-company", (Guid id, AssignCompanyRequest body, ReviewService svc) =>
            Review(() => svc.AssignCompanyAsync(id, body.CompanyCode.Trim().ToUpperInvariant(), body.Note)));
        review.MapPost("/approve", (Guid id, ApproveRequest body, ReviewService svc) => Review(() => svc.ApproveAsync(id, body.Note)));
        review.MapPost("/reject", (Guid id, RejectRequest body, ReviewService svc) => Review(() => svc.RejectAsync(id, body.Reason)));
    }

    private static async Task<IResult> UploadAsync(HttpRequest request, DocumentIntakeService intake, ScopedCompanyAccess access, CancellationToken ct)
    {
        if (!request.HasFormContentType) return Results.BadRequest(new { error = "Send the PDFs as multipart/form-data in field 'files'." });
        IFormCollection form;
        try { form = await request.ReadFormAsync(ct); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or BadHttpRequestException)
        {
            return Results.BadRequest(new { error = "The upload could not be read. Send the PDFs as multipart/form-data in field 'files'." });
        }
        var company = form["companyCode"].FirstOrDefault()?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(company)) company = null;

        if (company is not null && !access.CanAccess(company))
            return Results.Problem($"You do not have access to {company}.", statusCode: StatusCodes.Status403Forbidden);
        if (company is null && !access.AllCompanies)
        {
            if (access.Companies.Count != 1)
                return Results.BadRequest(new { error = "Choose the company (companyCode) these invoices are for." });
            company = access.Companies.First();
        }
        if (form.Files.Count == 0) return Results.BadRequest(new { error = "No files were sent." });

        var accepted = new List<UploadResult>();
        var rejected = new List<UploadError>();
        foreach (var file in form.Files)
        {
            if (file.Length > DocumentIntakeService.MaxBytes) { rejected.Add(new(file.FileName, "File is larger than 25 MB.")); continue; }
            using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer, ct);
            try
            {
                var r = await intake.SubmitAsync(file.FileName, buffer.ToArray(), company, ct);
                accepted.Add(new(r.DocumentId, r.JobId, r.FileName, r.Duplicate));
            }
            catch (IntakeException ex) { rejected.Add(new(file.FileName, ex.Message)); }
        }
        var response = new UploadResponse(accepted, rejected);
        return accepted.Any(a => !a.Duplicate) ? Results.Accepted(value: response) : Results.Ok(response);
    }

    private static async Task<IResult> Review(Func<Task<InvoiceRecord?>> action)
    {
        try
        {
            return await action() is { } invoice ? Results.Ok(InvoiceSummaryDto.From(invoice, invoice.Lines.Count)) : Results.NotFound();
        }
        catch (ReviewException ex) { return Results.BadRequest(new { error = ex.Message }); }
    }

    private static async Task<List<InvoiceSummaryDto>> Summaries(IQueryable<InvoiceRecord> query)
    {
        var rows = await query.Select(i => new { Invoice = i, Lines = i.Lines.Count }).ToListAsync();
        return rows.Select(r => InvoiceSummaryDto.From(r.Invoice, r.Lines)).ToList();
    }

    private static async Task<List<DocumentDto>> ToDtos(EarsDbContext db, IReadOnlyList<SourceDocument> docs)
    {
        var ids = docs.Select(d => d.Id).ToList();
        var jobs = await db.Jobs.AsNoTracking().Where(j => ids.Contains(j.DocumentId)).ToListAsync();
        var invoices = await db.Invoices.AsNoTracking().Where(i => ids.Contains(i.DocumentId)).Select(i => new { i.Id, i.DocumentId }).ToListAsync();
        return docs.Select(d =>
        {
            var job = jobs.Where(j => j.DocumentId == d.Id).OrderByDescending(j => j.CreatedAt).FirstOrDefault();
            return new DocumentDto(d.Id, d.FileName, d.CompanyCode, d.Status.ToString(), d.UploadedBy, d.UploadedAt, d.SizeBytes, d.Error,
                invoices.FirstOrDefault(i => i.DocumentId == d.Id)?.Id, job?.Status.ToString(), job?.Attempts);
        }).ToList();
    }
}
