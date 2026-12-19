namespace Ears.Domain.Processing;

/// <summary>
/// What the Business reports: one waste activity in kg, calculated from one invoice line with an approved rule.
/// Kept separate from the invoice line so charges and levies never become activities, and every
/// reported kg can be traced to its line, rule version and calculation basis.
/// </summary>
public sealed class EnvironmentalActivity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid InvoiceId { get; set; }
    public Guid InvoiceLineId { get; set; }
    public string? CompanyCode { get; set; }
    public string ActivityType { get; set; } = "Waste";
    /// <summary>yyyy-MM, from the service date (or the invoice date when the line has none).</summary>
    public required string Period { get; set; }
    public DateOnly? ServiceDate { get; set; }
    public string? WasteStreamId { get; set; }
    public string? WasteStream { get; set; }
    public string? Treatment { get; set; }
    /// <summary>Null when it could not be calculated (the invoice is then in review).</summary>
    public decimal? QuantityKg { get; set; }
    public string Unit { get; set; } = "kg";
    public required string Method { get; set; }
    /// <summary>The conversion factor used: 1 (weighed kg), 1,000 (tonnes) or kg per bin.</summary>
    public decimal? Factor { get; set; }
    public bool IsEstimate { get; set; }
    public required string Basis { get; set; }
    public required string RulesVersion { get; set; }
    public string? Problem { get; set; }
    public DateTimeOffset CalculatedAt { get; set; }
    /// <summary>The latest closed monthly report that included this activity (audit question 7).</summary>
    public Guid? ReportSnapshotId { get; set; }
}
