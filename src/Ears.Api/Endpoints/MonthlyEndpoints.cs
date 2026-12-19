using Ears.Api.Security;
using Ears.Infrastructure.Jobs;
using Ears.Infrastructure.Reporting;

namespace Ears.Api.Endpoints;

/// <summary>Step 7: monthly Excel reports, closing and reopening.</summary>
public static class MonthlyEndpoints
{
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static void MapMonthlyEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/periods", async (MonthlyReportService svc, string? company) =>
            Results.Ok(await svc.GetPeriodsAsync(string.IsNullOrWhiteSpace(company) ? null : company.Trim().ToUpperInvariant())));

        var period = api.MapGroup("/periods/{company}/{period}");

        // Closed month: the issued file. Open or reopened month: a DRAFT built from what is approved right now.
        period.MapGet("/workbook", async (string company, string period, MonthlyReportService svc, ScopedCompanyAccess access) =>
        {
            company = company.ToUpperInvariant();
            if (!MonthlyReportService.IsPeriod(period)) return Results.BadRequest(new { error = "The month must be yyyy-MM." });
            if (!access.CanAccess(company)) return Results.NotFound();
            var latest = (await svc.GetPeriodsAsync(company)).FirstOrDefault(p => p.Period == period);
            if (latest?.Status == "Closed" && (await svc.GetSnapshotsAsync(company, period)).FirstOrDefault() is { } snapshot)
                return await Snapshot(svc, snapshot.Id);
            var (name, content) = await svc.BuildDraftAsync(company, period);
            return Results.File(content, Xlsx, name);
        });

        period.MapPost("/close", (string company, string period, CloseRequest? body, MonthlyReportService svc) =>
            Run(async () => SnapshotDto.From(await svc.CloseAsync(company.ToUpperInvariant(), period, body?.Note)))).RequireAuthorization("ApproveReport");

        period.MapPost("/reopen", (string company, string period, ReopenRequest body, MonthlyReportService svc) =>
            Run(async () => await svc.ReopenAsync(company.ToUpperInvariant(), period, body.Reason))).RequireAuthorization("ApproveReport");

        period.MapGet("/snapshots", async (string company, string period, MonthlyReportService svc) =>
            (await svc.GetSnapshotsAsync(company.ToUpperInvariant(), period)).Select(SnapshotDto.From));

        api.MapGet("/snapshots/{id:guid}/file", (Guid id, MonthlyReportService svc) => Snapshot(svc, id));

        // Consolidated workbook across all companies, for central users only (Addendum: group reporting).
        api.MapGet("/group/{period}/workbook", async (string period, MonthlyReportService svc, ScopedCompanyAccess access) =>
        {
            if (!access.AllCompanies) return Results.Problem("The group report needs access to all companies.", statusCode: StatusCodes.Status403Forbidden);
            if (!MonthlyReportService.IsPeriod(period)) return Results.BadRequest(new { error = "The month must be yyyy-MM." });
            var (name, content) = await svc.BuildDraftAsync(null, period);
            return Results.File(content, Xlsx, name);
        });
    }

    private static async Task<IResult> Snapshot(MonthlyReportService svc, Guid id)
    {
        try
        {
            return await svc.ReadSnapshotAsync(id) is { } s ? Results.File(s.Content, Xlsx, s.Snapshot.FileName) : Results.NotFound();
        }
        catch (ReviewException ex) { return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict); }
    }

    private static async Task<IResult> Run<T>(Func<Task<T>> action)
    {
        try { return Results.Ok(await action()); }
        catch (ReviewException ex) { return Results.BadRequest(new { error = ex.Message }); }
    }
}
