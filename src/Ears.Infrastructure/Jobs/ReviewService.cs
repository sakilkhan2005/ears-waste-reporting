using Ears.Domain.Processing;
using Ears.Infrastructure.Persistence;
using Ears.Infrastructure.Reporting;
using Microsoft.EntityFrameworkCore;

namespace Ears.Infrastructure.Jobs;

public sealed class ReviewException(string message) : Exception(message);

/// <summary>Reviewer actions on an extracted invoice. Every action is written to the audit log.</summary>
public sealed class ReviewService(EarsDbContext db, TimeProvider clock)
{
    private const string CompanyReasonPrefix = "Company not decided";

    public async Task<InvoiceRecord?> AssignCompanyAsync(Guid invoiceId, string companyCode, string? note, CancellationToken cancellationToken = default)
    {
        var invoice = await Load(invoiceId, cancellationToken);
        if (invoice is null) return null;
        if (!await db.Companies.AnyAsync(c => c.Code == companyCode, cancellationToken)) throw new ReviewException($"Unknown company '{companyCode}'.");
        if (!db.Access.AllCompanies && !db.Access.Companies.Contains(companyCode)) throw new ReviewException($"You do not have access to {companyCode}.");
        if (invoice.Status is InvoiceStatus.Approved or InvoiceStatus.Rejected) throw new ReviewException($"Invoice is already {invoice.Status}.");

        var previous = invoice.CompanyCode;
        invoice.CompanyCode = companyCode;
        foreach (var line in invoice.Lines) line.CompanyCode = companyCode;
        foreach (var activity in await db.Activities.IgnoreQueryFilters().Where(a => a.InvoiceId == invoice.Id).ToListAsync(cancellationToken))
            activity.CompanyCode = companyCode;
        invoice.ReviewReasons = invoice.ReviewReasons.Where(r => !r.StartsWith(CompanyReasonPrefix, StringComparison.Ordinal)).ToList();
        invoice.Status = invoice.ReviewReasons.Count == 0 ? InvoiceStatus.Ready : InvoiceStatus.NeedsReview;
        Audit(invoice, "CompanyAssigned", $"{previous ?? "none"} -> {companyCode}. {note}".Trim());
        await db.SaveChangesAsync(cancellationToken);
        return invoice;
    }

    public async Task<InvoiceRecord?> ApproveAsync(Guid invoiceId, string? note, CancellationToken cancellationToken = default)
    {
        var invoice = await Load(invoiceId, cancellationToken);
        if (invoice is null) return null;
        if (invoice.CompanyCode is null) throw new ReviewException("Assign a company before approving.");
        if (invoice.Status == InvoiceStatus.Rejected) throw new ReviewException("A rejected invoice cannot be approved.");
        var closed = await MonthlyReportService.ClosedPeriodsForInvoiceAsync(db, invoice.Id, invoice.CompanyCode, cancellationToken);
        if (closed.Count > 0)
            throw new ReviewException($"{string.Join(", ", closed)} for {invoice.CompanyCode} is closed. Reopen the month, then recalculate and approve this late invoice.");
        if (invoice.ReviewReasons.Count > 0 && string.IsNullOrWhiteSpace(note))
            throw new ReviewException("This invoice has open review reasons: add a note explaining why it is approved.");

        invoice.Status = InvoiceStatus.Approved;
        Stamp(invoice, note);
        Audit(invoice, "Approved", note);
        await db.SaveChangesAsync(cancellationToken);
        return invoice;
    }

    public async Task<InvoiceRecord?> RejectAsync(Guid invoiceId, string reason, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new ReviewException("A reason is required to reject an invoice.");
        var invoice = await Load(invoiceId, cancellationToken);
        if (invoice is null) return null;
        if (invoice.Status == InvoiceStatus.Approved) throw new ReviewException("An approved invoice cannot be rejected.");

        invoice.Status = InvoiceStatus.Rejected;
        Stamp(invoice, reason);
        Audit(invoice, "Rejected", reason);
        await db.SaveChangesAsync(cancellationToken);
        return invoice;
    }

    private Task<InvoiceRecord?> Load(Guid id, CancellationToken ct) =>
        db.Invoices.Include(i => i.Lines).FirstOrDefaultAsync(i => i.Id == id, ct);

    private void Stamp(InvoiceRecord invoice, string? note)
    {
        invoice.ReviewedBy = db.Access.UserName;
        invoice.ReviewedAt = clock.GetUtcNow();
        invoice.ReviewNote = note;
    }

    private void Audit(InvoiceRecord invoice, string action, string? details) =>
        db.AuditEvents.Add(new AuditEvent
        {
            At = clock.GetUtcNow(), User = db.Access.UserName, Action = action, EntityType = "Invoice",
            EntityId = invoice.Id, CompanyCode = invoice.CompanyCode, Details = details,
        });
}
