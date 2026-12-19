using Ears.Application.Abstractions;
using Ears.Application.Adapters;
using Ears.Application.Companies;
using Ears.Application.Processing;
using Ears.Application.Validation;
using Ears.Domain.Processing;
using Ears.Infrastructure.Engines;
using Ears.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Ears.Infrastructure.Jobs;

/// <summary>
/// Runs extraction for queued documents: read the original from storage → engine chain (Content Understanding,
/// then Document Intelligence) → vendor adapter or generic fallback → company → validation → kg calculation → save.
/// Runs with system access (all companies); the result is then protected by company like everything else.
/// </summary>
public sealed class DocumentProcessor(EarsDbContext db, JobQueue queue, IDocumentStore store, EngineChain engines, CalculationService calculation, TimeProvider clock)
{
    /// <summary>Processes jobs until the queue has nothing available. Returns how many jobs were taken.</summary>
    public async Task<int> RunPendingAsync(string workerId, int maxJobs = int.MaxValue, CancellationToken cancellationToken = default)
    {
        var count = 0;
        while (count < maxJobs && await queue.ClaimAsync(workerId, cancellationToken) is { } job)
        {
            count++;
            var document = await db.Documents.IgnoreQueryFilters().FirstAsync(d => d.Id == job.DocumentId, cancellationToken);
            try
            {
                document.Status = DocumentStatus.Processing;
                await ProcessAsync(document, cancellationToken);
                await queue.CompleteAsync(job, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                db.ChangeTracker.Clear();
                job = await db.Jobs.FirstAsync(j => j.Id == job.Id, cancellationToken);
                document = await db.Documents.IgnoreQueryFilters().FirstAsync(d => d.Id == job.DocumentId, cancellationToken);
                var retry = await queue.FailAsync(job, ex.Message, cancellationToken);
                document.Status = retry ? DocumentStatus.Queued : DocumentStatus.Failed;
                document.Error = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;
                db.AuditEvents.Add(new AuditEvent
                {
                    At = clock.GetUtcNow(), User = "system", Action = retry ? "ExtractionRetry" : "ExtractionFailed",
                    EntityType = "Document", EntityId = document.Id, CompanyCode = document.CompanyCode, Details = document.Error,
                });
                await db.SaveChangesAsync(cancellationToken);
            }
        }
        return count;
    }

    private async Task ProcessAsync(SourceDocument document, CancellationToken cancellationToken)
    {
        var pdf = await store.ReadAsync(document.BlobPath, cancellationToken);
        var result = await engines.AnalyzeAsync(pdf, cancellationToken);

        var companies = await db.Companies.AsNoTracking().ToListAsync(cancellationToken);
        var accounts = await db.VendorAccounts.AsNoTracking().ToListAsync(cancellationToken);
        var processor = new InvoiceProcessor(VendorAdapters.All(), new CompanyResolver(companies, accounts), new InvoiceValidator());
        var processed = processor.Process(result);
        var reasons = processed.ReviewReasons.ToList();

        if (document.CompanyCode is { } uploadedFor && processed.Company.CompanyCode is { } found && found != uploadedFor)
            reasons.Add($"Uploaded for {uploadedFor}, but the invoice belongs to {found}.");

        var inv = processed.Invoice;
        if (!string.IsNullOrWhiteSpace(inv.InvoiceNumber))
        {
            var duplicate = await db.Invoices.IgnoreQueryFilters()
                .Where(i => i.DocumentId != document.Id && i.InvoiceNumber == inv.InvoiceNumber && i.VendorName == inv.VendorName && i.Status != InvoiceStatus.Rejected)
                .Select(i => (Guid?)i.Id).FirstOrDefaultAsync(cancellationToken);
            if (duplicate is not null) reasons.Add($"Possible duplicate: invoice {inv.InvoiceNumber} from {inv.VendorName} was already extracted ({duplicate}).");
        }

        // re-processing replaces the previous result for this document
        var previous = await db.Invoices.IgnoreQueryFilters().Include(i => i.Lines).Where(i => i.DocumentId == document.Id).ToListAsync(cancellationToken);
        var previousIds = previous.Select(p => p.Id).ToList();
        db.Activities.RemoveRange(await db.Activities.IgnoreQueryFilters().Where(a => previousIds.Contains(a.InvoiceId)).ToListAsync(cancellationToken));
        db.Invoices.RemoveRange(previous);

        var company = processed.Company.CompanyCode;
        var record = new InvoiceRecord
        {
            DocumentId = document.Id,
            CompanyCode = company,
            CompanyMatchMethod = processed.Company.Method,
            CompanyMatchReason = processed.Company.Reason,
            Status = reasons.Count == 0 ? InvoiceStatus.Ready : InvoiceStatus.NeedsReview,
            Engine = result.Engine,
            Tier = processed.Tier.ToString(),
            AdapterKey = processed.AdapterKey,
            VendorName = inv.VendorName, VendorAbn = inv.VendorAbn, VendorAccountNumber = inv.VendorAccountNumber,
            BillToName = inv.BillToName, BillToAbn = inv.BillToAbn, SiteAddress = inv.SiteAddress,
            InvoiceNumber = inv.InvoiceNumber, InvoiceDate = inv.InvoiceDate, DueDate = inv.DueDate, PoNumber = inv.PoNumber,
            Currency = inv.Currency, SubtotalExGst = inv.SubtotalExGst, Gst = inv.Gst, TotalIncGst = inv.TotalIncGst, PageCount = inv.PageCount,
            ReviewReasons = reasons,
            Issues = processed.Issues.Select(i => $"{i.Severity} {i.Code}: {i.Message}").ToList(),
            ExtractedAt = clock.GetUtcNow(),
            Lines = inv.Lines.Select(l => new InvoiceLineRecord
            {
                CompanyCode = company, LineNo = l.LineNo, Page = l.Page, ServiceDate = l.ServiceDate, ItemCode = l.ItemCode,
                Description = l.Description, CustomerRef = l.CustomerRef, SalesOrder = l.SalesOrder, Quantity = l.Quantity, Uom = l.Uom,
                BinSize = l.BinSize, WeightKg = l.WeightKg, UnitPrice = l.UnitPrice, AmountExGst = l.AmountExGst, Gst = l.Gst,
                AmountIncGst = l.AmountIncGst, LineType = l.LineType.ToString(),
            }).ToList(),
        };
        db.Invoices.Add(record);
        var calc = await calculation.ApplyAsync(record, cancellationToken); // kg per line; problems send the invoice to review
        document.Status = DocumentStatus.Extracted;
        document.Error = null;
        db.AuditEvents.Add(new AuditEvent
        {
            At = clock.GetUtcNow(), User = "system", Action = "Extracted", EntityType = "Invoice", EntityId = record.Id, CompanyCode = company,
            Details = $"{result.Engine}, {record.Tier}{(record.AdapterKey is null ? "" : " " + record.AdapterKey)}, {record.Lines.Count} lines, {CalculationService.Summary(calc)}, {record.Status}",
        });
        await db.SaveChangesAsync(cancellationToken);
    }
}
