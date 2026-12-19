using System.Security.Cryptography;
using Ears.Application.Abstractions;
using Ears.Domain.Processing;
using Ears.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Ears.Infrastructure.Jobs;

public sealed record IntakeResult(Guid DocumentId, Guid? JobId, bool Duplicate, string FileName);

/// <summary>Accepts an uploaded PDF: stores the original, records it, and queues an extraction job – all in one transaction.</summary>
public sealed class DocumentIntakeService(EarsDbContext db, IDocumentStore store, TimeProvider clock)
{
    public const long MaxBytes = 25 * 1024 * 1024;

    public async Task<IntakeResult> SubmitAsync(string fileName, byte[] content, string? companyCode, CancellationToken cancellationToken = default)
    {
        if (content.Length == 0 || content.Length > MaxBytes) throw new IntakeException($"File must be between 1 byte and {MaxBytes / 1024 / 1024} MB.");
        if (content.Length < 5 || content[0] != '%' || content[1] != 'P' || content[2] != 'D' || content[3] != 'F' || content[4] != '-')
            throw new IntakeException("Only PDF files can be uploaded.");

        var hash = Convert.ToHexString(SHA256.HashData(content));
        var existing = await db.Documents.IgnoreQueryFilters().FirstOrDefaultAsync(d => d.ContentHash == hash, cancellationToken);
        if (existing is not null) return new IntakeResult(existing.Id, null, Duplicate: true, existing.FileName);

        var now = clock.GetUtcNow();
        var safeName = Path.GetFileName(fileName);
        var document = new SourceDocument
        {
            CompanyCode = companyCode,
            FileName = safeName.Length > 260 ? safeName[..260] : safeName,
            ContentHash = hash,
            SizeBytes = content.Length,
            BlobPath = $"{now:yyyy}/{now:MM}/{hash}.pdf",
            UploadedAt = now,
            UploadedBy = db.Access.UserName,
        };
        var job = new ProcessingJob { DocumentId = document.Id, CreatedAt = now, AvailableAt = now };

        await store.SaveAsync(document.BlobPath, content, cancellationToken);
        db.Documents.Add(document);
        db.Jobs.Add(job);
        db.AuditEvents.Add(new AuditEvent
        {
            At = now, User = db.Access.UserName, Action = "Uploaded", EntityType = "Document", EntityId = document.Id,
            CompanyCode = companyCode, Details = $"{document.FileName} ({content.Length:N0} bytes)",
        });
        await db.SaveChangesAsync(cancellationToken);
        return new IntakeResult(document.Id, job.Id, Duplicate: false, document.FileName);
    }
}

public sealed class IntakeException(string message) : Exception(message);
