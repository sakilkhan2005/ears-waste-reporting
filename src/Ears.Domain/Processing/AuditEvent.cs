namespace Ears.Domain.Processing;

/// <summary>Append-only record of who did what (upload, extraction, company assigned, approved, rejected).</summary>
public sealed class AuditEvent
{
    public long Id { get; set; }
    public DateTimeOffset At { get; set; }
    public required string User { get; set; }
    public required string Action { get; set; }
    public required string EntityType { get; set; }
    public Guid EntityId { get; set; }
    public string? CompanyCode { get; set; }
    public string? Details { get; set; }
}
