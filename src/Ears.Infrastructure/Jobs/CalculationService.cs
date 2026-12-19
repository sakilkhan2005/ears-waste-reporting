using Ears.Application.Calculation;
using Ears.Domain.Invoices;
using Ears.Domain.Processing;
using Ears.Infrastructure.Persistence;
using Ears.Infrastructure.Reporting;
using Microsoft.EntityFrameworkCore;

namespace Ears.Infrastructure.Jobs;

/// <summary>
/// Turns an extracted invoice's lines into environmental activities in kg using the configured rules
/// (config/calculation-rules.json). Replaces the invoice's previous activities, and adds a "Calculation:" review
/// reason for each line that cannot be calculated, so such invoices never reach the report as Ready.
/// </summary>
public sealed class CalculationService(EarsDbContext db, WasteCalculator calculator, TimeProvider clock)
{
    public const string ReasonPrefix = "Calculation:";

    public CalculationRules Rules => calculator.Rules;

    /// <summary>Calculates a tracked invoice (with its lines loaded). The caller saves.</summary>
    public async Task<InvoiceCalculation> ApplyAsync(InvoiceRecord invoice, CancellationToken cancellationToken = default)
    {
        if (invoice.Status is InvoiceStatus.Approved or InvoiceStatus.Rejected)
            throw new ReviewException($"Invoice is already {invoice.Status}; its activities are locked.");

        var lines = invoice.Lines.OrderBy(l => l.LineNo).ToList();
        var result = calculator.Calculate(invoice.VendorName, lines.Select(ToLine));

        var previous = await db.Activities.IgnoreQueryFilters().Where(a => a.InvoiceId == invoice.Id).ToListAsync(cancellationToken);
        db.Activities.RemoveRange(previous);

        var now = clock.GetUtcNow();
        foreach (var calc in result.Lines.Where(c => c.IsActivity))
        {
            var line = lines.First(l => l.LineNo == calc.LineNo);
            var date = line.ServiceDate ?? invoice.InvoiceDate;
            db.Activities.Add(new EnvironmentalActivity
            {
                InvoiceId = invoice.Id, InvoiceLineId = line.Id, CompanyCode = invoice.CompanyCode,
                Period = date?.ToString("yyyy-MM") ?? "unknown", ServiceDate = line.ServiceDate,
                WasteStreamId = calc.WasteStreamId, WasteStream = calc.WasteStream, Treatment = calc.Treatment,
                QuantityKg = calc.QuantityKg, Method = calc.Method, Factor = calc.Factor, IsEstimate = calc.IsEstimate, Basis = Trim(calc.Basis, 300)!,
                RulesVersion = result.RulesVersion, Problem = Trim(calc.Problem, 500), CalculatedAt = now,
            });
        }
        var reasons = invoice.ReviewReasons.Where(r => !r.StartsWith(ReasonPrefix, StringComparison.Ordinal)).ToList();
        reasons.AddRange(result.Problems.Select(p => $"{ReasonPrefix} {p}"));
        if (invoice.InvoiceDate is null && result.Lines.Any(c => c.IsActivity && lines.First(l => l.LineNo == c.LineNo).ServiceDate is null))
            reasons.Add($"{ReasonPrefix} no service date or invoice date, so the reporting month is unknown.");
        if (invoice.CompanyCode is { } company)
        {
            var months = db.Activities.Local.Where(a => a.InvoiceId == invoice.Id && db.Entry(a).State == EntityState.Added).Select(a => a.Period).Distinct().ToList();
            foreach (var closed in await MonthlyReportService.ClosedAmongAsync(db, company, months, cancellationToken))
                reasons.Add($"{ReasonPrefix} late invoice – {closed} for {company} is already closed. Reopen the month to include it.");
        }
        if (!result.Lines.Any(l => l.IsActivity))
            reasons.Add($"{ReasonPrefix} no waste service lines found, so nothing would be reported.");
        invoice.ReviewReasons = reasons;
        invoice.Status = reasons.Count == 0 ? InvoiceStatus.Ready : InvoiceStatus.NeedsReview;
        return result;
    }

    /// <summary>Reviewer action: recalculate with the current rules (e.g. after a bin weight was approved).</summary>
    public async Task<InvoiceRecord?> RecalculateAsync(Guid invoiceId, CancellationToken cancellationToken = default)
    {
        var invoice = await db.Invoices.Include(i => i.Lines).FirstOrDefaultAsync(i => i.Id == invoiceId, cancellationToken);
        if (invoice is null) return null;
        var closed = await MonthlyReportService.ClosedPeriodsForInvoiceAsync(db, invoice.Id, invoice.CompanyCode, cancellationToken);
        if (closed.Count > 0) throw new ReviewException($"{string.Join(", ", closed)} for {invoice.CompanyCode} is closed. Reopen the month before recalculating.");
        var result = await ApplyAsync(invoice, cancellationToken);
        db.AuditEvents.Add(new AuditEvent
        {
            At = clock.GetUtcNow(), User = db.Access.UserName, Action = "Recalculated", EntityType = "Invoice", EntityId = invoice.Id,
            CompanyCode = invoice.CompanyCode, Details = Summary(result),
        });
        await db.SaveChangesAsync(cancellationToken);
        return invoice;
    }

    public static string Summary(InvoiceCalculation r) =>
        $"rules {r.RulesVersion}: {r.Lines.Count(l => l.IsActivity)} activities, {r.TotalKg:0.###} kg, {r.Problems.Count()} problems";

    internal static InvoiceLine ToLine(InvoiceLineRecord l) => new()
    {
        LineNo = l.LineNo, Page = l.Page, ServiceDate = l.ServiceDate, ItemCode = l.ItemCode, Description = l.Description,
        CustomerRef = l.CustomerRef, SalesOrder = l.SalesOrder, Quantity = l.Quantity, Uom = l.Uom, BinSize = l.BinSize,
        WeightKg = l.WeightKg, UnitPrice = l.UnitPrice, AmountExGst = l.AmountExGst, Gst = l.Gst, AmountIncGst = l.AmountIncGst,
        LineType = Enum.TryParse<LineType>(l.LineType, true, out var t) ? t : LineType.Service,
    };

    private static string? Trim(string? s, int max) => s is null || s.Length <= max ? s : s[..max];
}
