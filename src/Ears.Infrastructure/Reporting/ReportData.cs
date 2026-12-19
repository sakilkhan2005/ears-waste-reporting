namespace Ears.Infrastructure.Reporting;

/// <summary>Everything one monthly workbook shows. Built from approved environmental activities only.</summary>
public sealed record ReportData(
    string? CompanyCode,          // null = group (all companies)
    string CompanyName,
    string Period,                // yyyy-MM
    int? Version,                 // null = draft (period not closed)
    string StatusText,
    string RulesVersion,
    bool RulesDraft,
    string GeneratedBy,
    DateTimeOffset GeneratedAt,
    IReadOnlyList<ReportActivity> Activities,
    IReadOnlyList<ReportException> Exceptions,
    int InvoicesApproved,
    int InvoicesAwaiting,
    int InvoicesRejected)
{
    public bool IsDraft => Version is null;
    public decimal TotalKg => Activities.Sum(a => a.Kg ?? 0m);
}

public sealed record ReportActivity(
    Guid ActivityId,
    string CompanyCode,
    Guid InvoiceId,
    string? InvoiceNumber,
    string? VendorName,
    string? VendorAbn,
    DateOnly? InvoiceDate,
    DateOnly? ServiceDate,
    string? Site,
    int LineNo,
    int? Page,
    string? Description,
    decimal? Quantity,
    string? Uom,
    string? BinSize,
    decimal? InvoiceWeightKg,
    string? WasteStream,
    string? Treatment,
    decimal? Kg,
    bool IsEstimate,
    string Method,
    decimal? Factor,
    string Basis,
    string RulesVersion,
    string? Problem,
    string FileName,
    string FileSha256,
    string Engine,
    DateTimeOffset ExtractedAt,
    string? ApprovedBy,
    DateTimeOffset? ApprovedAt,
    string? ApprovalNote);

public sealed record ReportException(string Type, string CompanyCode, string? InvoiceNumber, string? VendorName, int? LineNo, string? Description, string Status, string Detail);
