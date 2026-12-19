using Ears.Domain.Companies;

namespace Ears.Domain.Processing;

public enum InvoiceStatus { Ready, NeedsReview, Approved, Rejected }

/// <summary>An extracted invoice as stored: the standard invoice fields plus how it was read and its review state.</summary>
public sealed class InvoiceRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DocumentId { get; set; }

    /// <summary>Null until decided. Row-level security keeps each company's invoices separate.</summary>
    public string? CompanyCode { get; set; }
    public CompanyMatchMethod CompanyMatchMethod { get; set; }
    public string? CompanyMatchReason { get; set; }

    public InvoiceStatus Status { get; set; }
    public required string Engine { get; set; }
    public required string Tier { get; set; }
    public string? AdapterKey { get; set; }

    public string? VendorName { get; set; }
    public string? VendorAbn { get; set; }
    public string? VendorAccountNumber { get; set; }
    public string? BillToName { get; set; }
    public string? BillToAbn { get; set; }
    public string? SiteAddress { get; set; }
    public string? InvoiceNumber { get; set; }
    public DateOnly? InvoiceDate { get; set; }
    public DateOnly? DueDate { get; set; }
    public string? PoNumber { get; set; }
    public string Currency { get; set; } = "AUD";
    public decimal? SubtotalExGst { get; set; }
    public decimal? Gst { get; set; }
    public decimal? TotalIncGst { get; set; }
    public int? PageCount { get; set; }

    /// <summary>Why the invoice needs review, one reason per entry.</summary>
    public List<string> ReviewReasons { get; set; } = [];
    /// <summary>Validation results as "SEVERITY CODE: message".</summary>
    public List<string> Issues { get; set; } = [];

    public DateTimeOffset ExtractedAt { get; set; }
    public string? ReviewedBy { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? ReviewNote { get; set; }

    public List<InvoiceLineRecord> Lines { get; set; } = [];
}

public sealed class InvoiceLineRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid InvoiceId { get; set; }
    /// <summary>Copied from the invoice so row-level security can filter lines directly.</summary>
    public string? CompanyCode { get; set; }
    public int LineNo { get; set; }
    public int? Page { get; set; }
    public DateOnly? ServiceDate { get; set; }
    public string? ItemCode { get; set; }
    public string? Description { get; set; }
    public string? CustomerRef { get; set; }
    public string? SalesOrder { get; set; }
    public decimal? Quantity { get; set; }
    public string? Uom { get; set; }
    public string? BinSize { get; set; }
    public decimal? WeightKg { get; set; }
    public decimal? UnitPrice { get; set; }
    public decimal? AmountExGst { get; set; }
    public decimal? Gst { get; set; }
    public decimal? AmountIncGst { get; set; }
    public string LineType { get; set; } = "Service";
}
