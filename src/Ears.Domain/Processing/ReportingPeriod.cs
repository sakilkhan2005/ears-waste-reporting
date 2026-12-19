namespace Ears.Domain.Processing;

public enum PeriodStatus { Open, Closed, Reopened }

/// <summary>
/// One company's reporting month (each company closes its own month). Closing creates an
/// unchangeable <see cref="ReportSnapshot"/>; reopening needs a reason, and the next close creates a new version.
/// </summary>
public sealed class ReportingPeriod
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string CompanyCode { get; set; }
    /// <summary>yyyy-MM</summary>
    public required string Period { get; set; }
    public PeriodStatus Status { get; set; } = PeriodStatus.Open;
    /// <summary>Number of the latest closed report version (0 = never closed).</summary>
    public int Version { get; set; }
    public string? ClosedBy { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public string? ReopenedBy { get; set; }
    public DateTimeOffset? ReopenedAt { get; set; }
    public string? ReopenReason { get; set; }
    /// <summary>Optimistic concurrency: two people closing the same month at once cannot both win.</summary>
    public Guid ConcurrencyStamp { get; set; } = Guid.NewGuid();
}

/// <summary>An approved monthly report as it was issued: the workbook (write-once storage) with its SHA-256, and totals.</summary>
public sealed class ReportSnapshot
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ReportingPeriodId { get; set; }
    public required string CompanyCode { get; set; }
    public required string Period { get; set; }
    public int Version { get; set; }
    public required string FileName { get; set; }
    public required string BlobPath { get; set; }
    public required string Sha256 { get; set; }
    public long SizeBytes { get; set; }
    public decimal TotalKg { get; set; }
    public int ActivityCount { get; set; }
    public int InvoiceCount { get; set; }
    public required string RulesVersion { get; set; }
    public bool RulesDraft { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? Note { get; set; }
}
