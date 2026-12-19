using System.Globalization;
using System.Text;
using Ears.Domain.Processing;
using Ears.Infrastructure.Jobs;
using Ears.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Ears.Api.Endpoints;

/// <summary>Waste activities in kg, per invoice and as a report by company, month, waste stream and treatment.</summary>
public static class ReportEndpoints
{
    public static void MapReportEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/invoices/{id:guid}/activities", async (Guid id, EarsDbContext db) =>
        {
            if (!await db.Invoices.AnyAsync(i => i.Id == id)) return Results.NotFound();
            var rows = await (from a in db.Activities.AsNoTracking()
                              join l in db.InvoiceLines.AsNoTracking() on a.InvoiceLineId equals l.Id
                              where a.InvoiceId == id
                              orderby l.LineNo
                              select new { a, l.LineNo, l.Description }).ToListAsync();
            return Results.Ok(rows.Select(r => new ActivityDto(r.a.Id, r.LineNo, r.Description, r.a.Period, r.a.ServiceDate, r.a.WasteStreamId,
                r.a.WasteStream, r.a.Treatment, r.a.QuantityKg, r.a.Method, r.a.IsEstimate, r.a.Basis, r.a.RulesVersion, r.a.Problem)));
        });

        api.MapPost("/invoices/{id:guid}/recalculate", async (Guid id, CalculationService svc) =>
        {
            try
            {
                return await svc.RecalculateAsync(id) is { } invoice
                    ? Results.Ok(InvoiceSummaryDto.From(invoice, invoice.Lines.Count))
                    : Results.NotFound();
            }
            catch (ReviewException ex) { return Results.BadRequest(new { error = ex.Message }); }
        }).RequireAuthorization("Review");

        api.MapGet("/calculation-rules", (CalculationService svc) => Results.Ok(svc.Rules));

        // from/to are reporting months (yyyy-MM), inclusive. Only Ready and Approved invoices are reported;
        // kg on invoices still in review is shown separately so nothing is silently missing.
        api.MapGet("/reports/waste", async (EarsDbContext db, CalculationService svc, string? from, string? to, string? company, string? format) =>
        {
            if (!ValidMonth(from) || !ValidMonth(to)) return Results.BadRequest(new { error = "from and to are months: yyyy-MM." });
            company = string.IsNullOrWhiteSpace(company) ? null : company.Trim().ToUpperInvariant();

            var query = from a in db.Activities.AsNoTracking()
                        join i in db.Invoices.AsNoTracking() on a.InvoiceId equals i.Id
                        where i.Status != InvoiceStatus.Rejected
                        select new { a.CompanyCode, a.Period, a.WasteStreamId, a.WasteStream, a.Treatment, a.QuantityKg, a.IsEstimate, a.InvoiceId, i.Status };
            if (from is not null) query = query.Where(r => string.Compare(r.Period, from) >= 0);
            if (to is not null) query = query.Where(r => string.Compare(r.Period, to) <= 0);
            if (company is not null) query = query.Where(r => r.CompanyCode == company);
            var data = await query.ToListAsync(); // summed here: SQLite cannot sum decimals in SQL

            var reported = data.Where(r => r.Status is InvoiceStatus.Ready or InvoiceStatus.Approved).ToList();
            var pending = data.Where(r => r.Status == InvoiceStatus.NeedsReview).ToList();
            var rows = reported
                .GroupBy(r => (r.CompanyCode, r.Period, r.WasteStreamId, r.WasteStream, r.Treatment))
                .OrderBy(g => g.Key.CompanyCode).ThenBy(g => g.Key.Period).ThenBy(g => g.Key.WasteStream).ThenBy(g => g.Key.Treatment)
                .Select(g => new WasteReportRow(g.Key.CompanyCode, g.Key.Period, g.Key.WasteStreamId, g.Key.WasteStream, g.Key.Treatment,
                    g.Sum(r => r.QuantityKg ?? 0), g.Where(r => r.IsEstimate).Sum(r => r.QuantityKg ?? 0), g.Count(), g.Select(r => r.InvoiceId).Distinct().Count(), g.Count(r => r.QuantityKg is null)))
                .ToList();
            var report = new WasteReport(svc.Rules.Version, svc.Rules.IsDraft, from, to, company, "kg", rows.Sum(r => r.QuantityKg), rows,
                pending.Sum(r => r.QuantityKg ?? 0), pending.Select(r => r.InvoiceId).Distinct().Count(), pending.Count(r => r.QuantityKg is null));

            return string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase)
                ? Results.File(Encoding.UTF8.GetBytes(ToCsv(report)), "text/csv", $"waste-kg-{from ?? "all"}-{to ?? "all"}.csv")
                : Results.Ok(report);
        });
    }

    private static bool ValidMonth(string? m) =>
        m is null || DateOnly.TryParseExact(m + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    internal static string ToCsv(WasteReport r)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Company,Period,WasteStreamId,WasteStream,Treatment,QuantityKg,EstimatedKg,Activities,Invoices,UncalculatedActivities,RulesVersion,RulesStatus");
        var status = r.RulesDraft ? "DRAFT" : "APPROVED";
        foreach (var row in r.Rows)
            sb.AppendLine(string.Join(',', Csv(row.CompanyCode), row.Period, Csv(row.WasteStreamId), Csv(row.WasteStream), Csv(row.Treatment),
                row.QuantityKg.ToString("0.###", CultureInfo.InvariantCulture), row.EstimatedKg.ToString("0.###", CultureInfo.InvariantCulture),
                row.Activities, row.Invoices, row.UncalculatedActivities, Csv(r.RulesVersion), status));
        return sb.ToString();
    }

    /// <summary>Quotes when needed, and stops Excel treating text as a formula.</summary>
    private static string Csv(string? v)
    {
        if (string.IsNullOrEmpty(v)) return "";
        if (v[0] is '=' or '+' or '-' or '@') v = "'" + v;
        return v.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
    }
}
