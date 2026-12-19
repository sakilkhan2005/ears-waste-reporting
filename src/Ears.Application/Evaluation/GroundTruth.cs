using System.Text.Json;
using System.Text.Json.Serialization;
using Ears.Domain.Invoices;

namespace Ears.Application.Evaluation;

/// <summary>Manually verified expected result for one test invoice (samples/ground-truth/*.json).</summary>
public sealed class GroundTruth
{
    public required string File { get; init; }
    public string? ExpectedCompany { get; init; }
    public required StandardInvoice Invoice { get; init; }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    public static IReadOnlyList<GroundTruth> LoadFolder(string folder) =>
        Directory.GetFiles(folder, "*.json").OrderBy(f => f).Select(Load).ToList();

    public static GroundTruth Load(string path)
    {
        var dto = JsonSerializer.Deserialize<Dto>(System.IO.File.ReadAllText(path), Options)
                  ?? throw new InvalidDataException($"Cannot read {path}");
        var invoice = new StandardInvoice
        {
            VendorName = dto.VendorName, VendorAbn = dto.VendorAbn, VendorAccountNumber = dto.AccountNumber,
            BillToName = dto.BillToName, BillToAbn = dto.BillToAbn, InvoiceNumber = dto.InvoiceNumber,
            InvoiceDate = dto.InvoiceDate, DueDate = dto.DueDate, PoNumber = dto.PoNumber,
            SubtotalExGst = dto.SubtotalExGst, Gst = dto.Gst, TotalIncGst = dto.TotalIncGst, PageCount = dto.PageCount,
            Lines = dto.Lines.Select((l, i) => new InvoiceLine
            {
                LineNo = i + 1, Page = l.Page, ServiceDate = l.ServiceDate, ItemCode = l.ItemCode, Description = l.Description,
                CustomerRef = l.CustomerRef, SalesOrder = l.SalesOrder, Quantity = l.Quantity, Uom = l.Uom,
                WeightKg = l.WeightKg, AmountExGst = l.AmountExGst,
            }).ToList(),
        };
        return new GroundTruth { File = dto.File, ExpectedCompany = dto.ExpectedCompany, Invoice = invoice };
    }

    private sealed class Dto
    {
        public string File { get; set; } = "";
        public string? VendorName { get; set; }
        public string? VendorAbn { get; set; }
        public string? BillToName { get; set; }
        public string? BillToAbn { get; set; }
        public string? AccountNumber { get; set; }
        public string? ExpectedCompany { get; set; }
        public string? InvoiceNumber { get; set; }
        public DateOnly? InvoiceDate { get; set; }
        public DateOnly? DueDate { get; set; }
        public string? PoNumber { get; set; }
        public decimal? SubtotalExGst { get; set; }
        public decimal? Gst { get; set; }
        public decimal? TotalIncGst { get; set; }
        public int? PageCount { get; set; }
        public List<LineDto> Lines { get; set; } = [];
    }

    private sealed class LineDto
    {
        public DateOnly? ServiceDate { get; set; }
        public string? Description { get; set; }
        public decimal? Quantity { get; set; }
        public string? Uom { get; set; }
        public decimal? WeightKg { get; set; }
        public decimal? AmountExGst { get; set; }
        public string? ItemCode { get; set; }
        public string? SalesOrder { get; set; }
        public string? CustomerRef { get; set; }
        public int? Page { get; set; }
    }
}
