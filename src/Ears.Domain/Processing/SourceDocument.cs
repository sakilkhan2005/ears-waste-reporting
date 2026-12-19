namespace Ears.Domain.Processing;

public enum DocumentStatus { Queued, Processing, Extracted, Failed }

/// <summary>
/// An uploaded vendor invoice file. The original PDF is kept unchanged in blob storage (BlobPath) for audit.
/// The SHA-256 hash stops the same file being processed twice.
/// </summary>
public sealed class SourceDocument
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>Company chosen by the uploader, if any. The extracted invoice's company is decided separately.</summary>
    public string? CompanyCode { get; set; }
    public required string FileName { get; set; }
    public required string ContentHash { get; set; }
    public long SizeBytes { get; set; }
    public required string BlobPath { get; set; }
    public DateTimeOffset UploadedAt { get; set; }
    public required string UploadedBy { get; set; }
    public DocumentStatus Status { get; set; } = DocumentStatus.Queued;
    public string? Error { get; set; }
}
