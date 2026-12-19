using System.Globalization;
using System.Security.Cryptography;
using Ears.Application.Abstractions;
using Ears.Domain.Processing;
using Ears.Infrastructure.Jobs;
using Ears.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Ears.Infrastructure.Reporting;

public sealed class ReportingOptions
{
    /// <summary>
    /// Whether a month can be closed while the calculation rules are still DRAFT (not approved). True for
    /// development and UAT; set false in production so no audited report is issued on unapproved factors.
    /// </summary>
    public bool AllowCloseWithDraftRules { get; set; } = true;
}

public sealed record PeriodSummary(
    string CompanyCode, string Period, string Status, int Version,
    int InvoicesApproved, int InvoicesReady, int InvoicesNeedsReview, int InvoicesRejected,
    decimal ApprovedKg, decimal PendingKg, string? ClosedBy, DateTimeOffset? ClosedAt, string? ReopenReason)
{
    public int Blockers => InvoicesReady + InvoicesNeedsReview;
}

/// <summary>
/// Monthly reporting and closing: the workbook comes from approved activities only; closing
/// saves an unchangeable copy with its SHA-256 and marks each activity with the report it went into; a closed
/// month locks its invoices until it is reopened with a reason, and the next close issues a new version.
/// </summary>
public sealed class MonthlyReportService(EarsDbContext db, IDocumentStore store, CalculationService calculation, ReportingOptions options, TimeProvider clock)
{
    public static bool IsPeriod(string? p) =>
        p is { Length: 7 } && DateOnly.TryParseExact(p + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    // ---------------------------------------------------------------- overview

    public async Task<List<PeriodSummary>> GetPeriodsAsync(string? company, CancellationToken ct = default)
    {
        var acts = await (from a in db.Activities.AsNoTracking()
                          join i in db.Invoices.AsNoTracking() on a.InvoiceId equals i.Id
                          where a.CompanyCode != null && (company == null || a.CompanyCode == company)
                          select new { CompanyCode = a.CompanyCode!, a.Period, a.InvoiceId, a.QuantityKg, i.Status }).ToListAsync(ct);
        var periods = await db.Periods.AsNoTracking().Where(p => company == null || p.CompanyCode == company).ToListAsync(ct);

        var keys = acts.Select(a => (a.CompanyCode, a.Period)).Concat(periods.Select(p => (p.CompanyCode, p.Period)))
            .Where(k => IsPeriod(k.Item2)).Distinct();
        return keys.Select(k =>
        {
            var rows = acts.Where(a => a.CompanyCode == k.CompanyCode && a.Period == k.Item2).ToList();
            var invoices = rows.GroupBy(a => a.InvoiceId).Select(g => g.First().Status).ToList();
            var p = periods.FirstOrDefault(x => x.CompanyCode == k.CompanyCode && x.Period == k.Item2);
            return new PeriodSummary(k.CompanyCode, k.Item2, (p?.Status ?? PeriodStatus.Open).ToString(), p?.Version ?? 0,
                invoices.Count(s => s == InvoiceStatus.Approved), invoices.Count(s => s == InvoiceStatus.Ready),
                invoices.Count(s => s == InvoiceStatus.NeedsReview), invoices.Count(s => s == InvoiceStatus.Rejected),
                rows.Where(a => a.Status == InvoiceStatus.Approved).Sum(a => a.QuantityKg ?? 0),
                rows.Where(a => a.Status is InvoiceStatus.Ready or InvoiceStatus.NeedsReview).Sum(a => a.QuantityKg ?? 0),
                p?.ClosedBy, p?.ClosedAt, p?.Status == PeriodStatus.Reopened ? p.ReopenReason : null);
        }).OrderByDescending(s => s.Period).ThenBy(s => s.CompanyCode).ToList();
    }

    public Task<List<ReportSnapshot>> GetSnapshotsAsync(string company, string period, CancellationToken ct = default) =>
        db.Snapshots.AsNoTracking().Where(s => s.CompanyCode == company && s.Period == period).OrderByDescending(s => s.Version).ToListAsync(ct);

    // ---------------------------------------------------------------- workbooks

    /// <summary>The workbook as it stands now (labelled DRAFT unless closed), for one company or the group (company null).</summary>
    public async Task<(string FileName, byte[] Content)> BuildDraftAsync(string? company, string period, CancellationToken ct = default)
    {
        var data = await LoadAsync(company, period, version: null, ct);
        return (MonthlyWorkbook.FileName(data), MonthlyWorkbook.Build(data));
    }

    /// <summary>The issued file of a snapshot, after checking it is byte-for-byte what was issued.</summary>
    public async Task<(ReportSnapshot Snapshot, byte[] Content)?> ReadSnapshotAsync(Guid id, CancellationToken ct = default)
    {
        var snapshot = await db.Snapshots.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);
        if (snapshot is null) return null;
        var content = await store.ReadAsync(snapshot.BlobPath, ct);
        if (!Convert.ToHexStringLower(SHA256.HashData(content)).Equals(snapshot.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new ReviewException($"The stored file for {snapshot.FileName} does not match its SHA-256. It may have been altered; contact the administrator.");
        return (snapshot, content);
    }

    // ---------------------------------------------------------------- close / reopen

    public async Task<ReportSnapshot> CloseAsync(string company, string period, string? note, CancellationToken ct = default)
    {
        Guard(company, period);
        if (!await db.Companies.AnyAsync(c => c.Code == company, ct)) throw new ReviewException($"Unknown company '{company}'.");
        if (calculation.Rules.IsDraft && !options.AllowCloseWithDraftRules)
            throw new ReviewException($"The calculation rules ({calculation.Rules.Version}) are still DRAFT. Get them approved before closing a month.");

        var record = await db.Periods.FirstOrDefaultAsync(p => p.CompanyCode == company && p.Period == period, ct);
        if (record?.Status == PeriodStatus.Closed) throw new ReviewException($"{period} for {company} is already closed.");

        var waiting = await (from a in db.Activities
                             join i in db.Invoices on a.InvoiceId equals i.Id
                             where a.CompanyCode == company && a.Period == period && (i.Status == InvoiceStatus.Ready || i.Status == InvoiceStatus.NeedsReview)
                             select i.InvoiceNumber ?? i.Id.ToString()).Distinct().ToListAsync(ct);
        if (waiting.Count > 0)
            throw new ReviewException($"{waiting.Count} invoice(s) in {period} are not approved or rejected yet: {string.Join(", ", waiting.Take(10))}.");

        if (record is null)
        {
            record = new ReportingPeriod { CompanyCode = company, Period = period };
            db.Periods.Add(record);
        }
        var version = record.Version + 1;
        var data = await LoadAsync(company, period, version, ct);
        var content = MonthlyWorkbook.Build(data);
        var snapshot = new ReportSnapshot
        {
            ReportingPeriodId = record.Id, CompanyCode = company, Period = period, Version = version,
            FileName = MonthlyWorkbook.FileName(data), BlobPath = "", Sha256 = Convert.ToHexStringLower(SHA256.HashData(content)),
            SizeBytes = content.Length, TotalKg = data.TotalKg, ActivityCount = data.Activities.Count,
            InvoiceCount = data.Activities.Select(a => a.InvoiceId).Distinct().Count(), RulesVersion = data.RulesVersion, RulesDraft = data.RulesDraft,
            CreatedBy = db.Access.UserName, CreatedAt = data.GeneratedAt, Note = Trim(note),
        };
        snapshot.BlobPath = $"reports/{company}/{period}/v{version}-{snapshot.Id:N}.xlsx";
        await store.SaveAsync(snapshot.BlobPath, content, ct); // write-once storage

        db.Snapshots.Add(snapshot);
        record.Status = PeriodStatus.Closed;
        record.Version = version;
        record.ClosedBy = db.Access.UserName;
        record.ClosedAt = data.GeneratedAt;
        record.ConcurrencyStamp = Guid.NewGuid();

        var ids = data.Activities.Select(a => a.ActivityId).ToList();
        foreach (var activity in await db.Activities.Where(a => ids.Contains(a.Id)).ToListAsync(ct))
            activity.ReportSnapshotId = snapshot.Id;

        Audit("PeriodClosed", record, $"{snapshot.FileName}: {snapshot.TotalKg:0.###} kg, {snapshot.ActivityCount} activities, SHA-256 {snapshot.Sha256}. {note}".Trim());
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || ex.InnerException?.Message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase) == true
                                                || ex.InnerException?.Message.Contains("duplicate", StringComparison.OrdinalIgnoreCase) == true)
        {
            throw new ReviewException($"Someone else changed {period} for {company} at the same time. Refresh and try again.");
        }
        return snapshot;
    }

    public async Task<ReportingPeriod> ReopenAsync(string company, string period, string reason, CancellationToken ct = default)
    {
        Guard(company, period);
        if (string.IsNullOrWhiteSpace(reason)) throw new ReviewException("A reason is required to reopen a month.");
        var record = await db.Periods.FirstOrDefaultAsync(p => p.CompanyCode == company && p.Period == period, ct);
        if (record?.Status != PeriodStatus.Closed) throw new ReviewException($"{period} for {company} is not closed.");

        record.Status = PeriodStatus.Reopened;
        record.ReopenedBy = db.Access.UserName;
        record.ReopenedAt = clock.GetUtcNow();
        record.ReopenReason = Trim(reason);
        record.ConcurrencyStamp = Guid.NewGuid();
        Audit("PeriodReopened", record, $"v{record.Version} stays on record. Reason: {reason}");
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw new ReviewException($"Someone else changed {period} for {company} at the same time. Refresh and try again."); }
        return record;
    }

    private void Guard(string company, string period)
    {
        if (!IsPeriod(period)) throw new ReviewException("The month must be yyyy-MM.");
        if (!db.Access.AllCompanies && !db.Access.Companies.Contains(company)) throw new ReviewException($"You do not have access to {company}.");
    }

    private void Audit(string action, ReportingPeriod p, string details) =>
        db.AuditEvents.Add(new AuditEvent
        {
            At = clock.GetUtcNow(), User = db.Access.UserName, Action = action, EntityType = "ReportingPeriod",
            EntityId = p.Id, CompanyCode = p.CompanyCode, Details = details.Length > 2000 ? details[..2000] : details,
        });

    private static string? Trim(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Length > 1000 ? s[..1000] : s.Trim();

    // ---------------------------------------------------------------- data

    private async Task<ReportData> LoadAsync(string? company, string period, int? version, CancellationToken ct)
    {
        var activities = await db.Activities.AsNoTracking()
            .Where(a => a.Period == period && a.CompanyCode != null && (company == null || a.CompanyCode == company)).ToListAsync(ct);
        var (from, to) = Bounds(period);
        var invoiceIds = activities.Select(a => a.InvoiceId).Distinct().ToList();
        var invoices = await db.Invoices.AsNoTracking().Include(i => i.Lines)
            .Where(i => invoiceIds.Contains(i.Id)
                        || (i.CompanyCode != null && (company == null || i.CompanyCode == company) && i.InvoiceDate >= from && i.InvoiceDate <= to
                            && !db.Activities.Any(a => a.InvoiceId == i.Id)))
            .ToListAsync(ct);
        var docIds = invoices.Select(i => i.DocumentId).Distinct().ToList();
        var documents = await db.Documents.AsNoTracking().Where(d => docIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id, ct);
        var byId = invoices.ToDictionary(i => i.Id);

        var reported = new List<ReportActivity>();
        var exceptions = new List<ReportException>();
        foreach (var a in activities)
        {
            var inv = byId[a.InvoiceId];
            var line = inv.Lines.First(l => l.Id == a.InvoiceLineId);
            if (inv.Status != InvoiceStatus.Approved)
            {
                if (inv.Status != InvoiceStatus.Rejected)
                    exceptions.Add(new(inv.Status == InvoiceStatus.Ready ? "Awaiting approval" : "Needs review", a.CompanyCode!, inv.InvoiceNumber, inv.VendorName, line.LineNo,
                        line.Description, inv.Status.ToString(), a.QuantityKg is { } kg ? $"{kg:0.###} kg not included until approved" : a.Problem ?? "No kg calculated"));
                continue;
            }
            if (a.QuantityKg is null)
                exceptions.Add(new("No kg calculated", a.CompanyCode!, inv.InvoiceNumber, inv.VendorName, line.LineNo, line.Description, "Approved",
                    $"{a.Problem} Approved with note: {inv.ReviewNote}"));
            var doc = documents.GetValueOrDefault(inv.DocumentId);
            reported.Add(new ReportActivity(a.Id, a.CompanyCode!, inv.Id, inv.InvoiceNumber, inv.VendorName, inv.VendorAbn, inv.InvoiceDate, a.ServiceDate,
                inv.SiteAddress, line.LineNo, line.Page, line.Description, line.Quantity, line.Uom, line.BinSize, line.WeightKg, a.WasteStream, a.Treatment,
                a.QuantityKg, a.IsEstimate, a.Method, a.Factor, a.Basis, a.RulesVersion, a.Problem, doc?.FileName ?? "", doc?.ContentHash ?? "",
                inv.Engine, inv.ExtractedAt, inv.ReviewedBy, inv.ReviewedAt, inv.ReviewNote));
        }

        var withActivity = activities.Select(a => a.InvoiceLineId).ToHashSet();
        foreach (var inv in invoices)
        {
            if (inv.Status == InvoiceStatus.Rejected)
            {
                exceptions.Add(new("Rejected invoice", inv.CompanyCode ?? "", inv.InvoiceNumber, inv.VendorName, null, null, "Rejected", $"Not reported. {inv.ReviewNote}"));
                continue;
            }
            foreach (var line in inv.Lines.Where(l => !withActivity.Contains(l.Id) && LineMonth(l, inv) == period).OrderBy(l => l.LineNo))
                exceptions.Add(new("Excluded (not an activity)", inv.CompanyCode ?? "", inv.InvoiceNumber, inv.VendorName, line.LineNo, line.Description, inv.Status.ToString(),
                    line.LineType == "Service" ? "EX001 levy – the waste is counted on its own line" : $"EX002 {line.LineType.ToLowerInvariant()} – not an environmental activity"));
        }

        var companyName = company is null ? "Group (all companies)"
            : (await db.Companies.AsNoTracking().FirstOrDefaultAsync(c => c.Code == company, ct))?.LegalName ?? company;
        var statuses = invoices.Select(i => i.Status).ToList();
        var now = clock.GetUtcNow();
        var statusText = version is { } v
            ? $"Version {v}, closed by {db.Access.UserName} on {now.ToOffset(TimeSpan.FromHours(10)):dd/MM/yyyy HH:mm} AEST"
            : company is null ? "Group report generated on demand – each company closes its own month" : "DRAFT – the month is not closed";
        return new ReportData(company, companyName, period, version, statusText, calculation.Rules.Version, calculation.Rules.IsDraft,
            db.Access.UserName, now, reported, exceptions.OrderBy(e => e.Type).ThenBy(e => e.InvoiceNumber).ThenBy(e => e.LineNo).ToList(),
            statuses.Count(s => s == InvoiceStatus.Approved), statuses.Count(s => s is InvoiceStatus.Ready or InvoiceStatus.NeedsReview),
            statuses.Count(s => s == InvoiceStatus.Rejected));
    }

    private static string? LineMonth(InvoiceLineRecord l, InvoiceRecord i) => (l.ServiceDate ?? i.InvoiceDate)?.ToString("yyyy-MM");

    private static (DateOnly From, DateOnly To) Bounds(string period)
    {
        var from = DateOnly.ParseExact(period + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return (from, from.AddMonths(1).AddDays(-1));
    }

    // ---------------------------------------------------------------- locking

    /// <summary>Closed months (yyyy-MM) among those an invoice's activities fall in, for its company.</summary>
    public static async Task<List<string>> ClosedPeriodsForInvoiceAsync(EarsDbContext db, Guid invoiceId, string? company, CancellationToken ct)
    {
        if (company is null) return [];
        var months = await db.Activities.IgnoreQueryFilters().Where(a => a.InvoiceId == invoiceId).Select(a => a.Period).Distinct().ToListAsync(ct);
        return await ClosedAmongAsync(db, company, months, ct);
    }

    public static async Task<List<string>> ClosedAmongAsync(EarsDbContext db, string company, IReadOnlyCollection<string> months, CancellationToken ct) =>
        await db.Periods.IgnoreQueryFilters()
            .Where(p => p.CompanyCode == company && months.Contains(p.Period) && p.Status == PeriodStatus.Closed)
            .Select(p => p.Period).OrderBy(p => p).ToListAsync(ct);
}
