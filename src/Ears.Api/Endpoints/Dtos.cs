using Ears.Domain.Processing;

namespace Ears.Api.Endpoints;

public sealed record UploadResult(Guid DocumentId, Guid? JobId, string FileName, bool Duplicate);
public sealed record UploadError(string FileName, string Error);
public sealed record UploadResponse(IReadOnlyList<UploadResult> Accepted, IReadOnlyList<UploadError> Rejected);

public sealed record DocumentDto(Guid Id, string FileName, string? CompanyCode, string Status, string UploadedBy, DateTimeOffset UploadedAt,
    long SizeBytes, string? Error, Guid? InvoiceId, string? JobStatus, int? Attempts);

public sealed record InvoiceSummaryDto(Guid Id, Guid DocumentId, string? CompanyCode, string Status, string? VendorName, string? InvoiceNumber,
    DateOnly? InvoiceDate, decimal? SubtotalExGst, decimal? TotalIncGst, int LineCount, string Tier, string? AdapterKey,
    IReadOnlyList<string> ReviewReasons, DateTimeOffset ExtractedAt)
{
    public static InvoiceSummaryDto From(InvoiceRecord i, int lineCount) => new(i.Id, i.DocumentId, i.CompanyCode, i.Status.ToString(), i.VendorName,
        i.InvoiceNumber, i.InvoiceDate, i.SubtotalExGst, i.TotalIncGst, lineCount, i.Tier, i.AdapterKey, i.ReviewReasons, i.ExtractedAt);
}

public sealed record AssignCompanyRequest(string CompanyCode, string? Note);
public sealed record ApproveRequest(string? Note);
public sealed record RejectRequest(string Reason);

public sealed record ActivityDto(Guid Id, int LineNo, string? LineDescription, string Period, DateOnly? ServiceDate, string? WasteStreamId,
    string? WasteStream, string? Treatment, decimal? QuantityKg, string Method, bool IsEstimate, string Basis, string RulesVersion, string? Problem);

public sealed record WasteReportRow(string? CompanyCode, string Period, string? WasteStreamId, string? WasteStream, string? Treatment,
    decimal QuantityKg, decimal EstimatedKg, int Activities, int Invoices, int UncalculatedActivities = 0);

public sealed record WasteReport(string RulesVersion, bool RulesDraft, string? From, string? To, string? Company, string Unit,
    decimal TotalKg, IReadOnlyList<WasteReportRow> Rows, decimal PendingReviewKg, int PendingReviewInvoices, int UncalculatedActivities);

public sealed record CloseRequest(string? Note);
public sealed record ReopenRequest(string Reason);

public sealed record SnapshotDto(Guid Id, string CompanyCode, string Period, int Version, string FileName, string Sha256, long SizeBytes,
    decimal TotalKg, int ActivityCount, int InvoiceCount, string RulesVersion, bool RulesDraft, string CreatedBy, DateTimeOffset CreatedAt, string? Note)
{
    public static SnapshotDto From(ReportSnapshot s) => new(s.Id, s.CompanyCode, s.Period, s.Version, s.FileName, s.Sha256, s.SizeBytes, s.TotalKg,
        s.ActivityCount, s.InvoiceCount, s.RulesVersion, s.RulesDraft, s.CreatedBy, s.CreatedAt, s.Note);
}
