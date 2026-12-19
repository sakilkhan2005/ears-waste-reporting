namespace Ears.Domain.Invoices;

/// <summary>
/// The one common structure every vendor invoice is normalised into, whatever engine or adapter produced it.
/// Nothing on the original invoice is dropped: charges, levies and notes are kept as lines with a <see cref="LineType"/>.
/// </summary>
public sealed class StandardInvoice
{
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
    public bool IsCreditNote { get; set; }

    public List<InvoiceLine> Lines { get; set; } = [];

    /// <summary>Per-field confidence reported by the extraction engine (0..1), keyed by property name.</summary>
    public Dictionary<string, double> FieldConfidence { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class InvoiceLine
{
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
    public LineType LineType { get; set; } = LineType.Service;
    public double? Confidence { get; set; }
}

public enum LineType
{
    Service,   // a service that may become an environmental activity
    Charge,    // fuel levy, transport, washing, certificate - kept but never an activity
    Subtotal,  // "Continued..." / carried-forward rows - never counted
    Note,      // "Service Attempted - Bin Empty/Unavailable" etc.
}
