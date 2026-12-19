using System.Diagnostics;
using Azure;
using Azure.AI.ContentUnderstanding;
using Azure.Identity;
using Ears.Application.Abstractions;
using Ears.Application.Text;
using Ears.Domain.Invoices;
using Ears.Infrastructure.Configuration;

namespace Ears.Infrastructure.Engines;

/// <summary>
/// Azure Content Understanding (Microsoft Foundry). Uses prebuilt-invoice by default; set AnalyzerId to a custom
/// analyzer with environmental fields (WasteWeightKg, BinSize, WasteType...) once the POC shows it is worth it.
/// Field names differ between analyzers, so several candidate names are tried for each standard field.
/// </summary>
public sealed class ContentUnderstandingEngine : IDocumentAnalysisEngine
{
    private readonly ContentUnderstandingClient _client;
    private readonly string _analyzerId;

    public ContentUnderstandingEngine(ContentUnderstandingOptions options)
    {
        var endpoint = new Uri(options.Endpoint ?? throw new ArgumentException("ContentUnderstanding:Endpoint is required."));
        _client = string.IsNullOrWhiteSpace(options.Key)
            ? new ContentUnderstandingClient(endpoint, new DefaultAzureCredential())
            : new ContentUnderstandingClient(endpoint, new AzureKeyCredential(options.Key));
        _analyzerId = options.AnalyzerId;
    }

    public string Name => $"ContentUnderstanding:{_analyzerId}";

    public async Task<EngineResult> AnalyzeAsync(byte[] pdf, CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();
        Operation<AnalysisResult> operation = await _client.AnalyzeBinaryAsync(
            WaitUntil.Completed, _analyzerId, BinaryData.FromBytes(pdf), cancellationToken: cancellationToken);
        var result = operation.Value;
        var raw = operation.GetRawResponse().Content.ToString();

        var invoice = new StandardInvoice();
        var text = string.Empty;
        if (result.Contents?.FirstOrDefault() is DocumentContent doc)
        {
            text = doc.Markdown ?? string.Empty;
            invoice.PageCount = doc.Pages?.Count;
            var f = doc.Fields ?? new Dictionary<string, ContentField>();
            invoice.VendorName = Str(f, "VendorName");
            invoice.VendorAbn = Parse.Digits(Str(f, "VendorTaxId"));
            invoice.BillToName = Str(f, "CustomerName", "BillingAddressRecipient");
            invoice.BillToAbn = Parse.Digits(Str(f, "CustomerTaxId"));
            invoice.VendorAccountNumber = Str(f, "CustomerId");
            invoice.InvoiceNumber = Str(f, "InvoiceId", "InvoiceNumber");
            invoice.InvoiceDate = DateField(f, "InvoiceDate");
            invoice.DueDate = DateField(f, "DueDate");
            invoice.PoNumber = Str(f, "PurchaseOrderNumber", "PurchaseOrder");
            invoice.SubtotalExGst = Money(f, "SubtotalAmount", "SubTotal", "Subtotal");
            invoice.Gst = Money(f, "TotalTaxAmount", "TotalTax", "TaxAmount");
            invoice.TotalIncGst = Money(f, "TotalAmount", "InvoiceTotal", "AmountDue");
            foreach (var (key, field) in f)
                if (field.Confidence is { } c) invoice.FieldConfidence[key] = c;

            if (Find(f, "LineItems", "Items") is ContentArrayField items)
            {
                for (var i = 0; i < items.Count; i++)
                {
                    if (items[i] is not ContentObjectField item || item.Value is null) continue;
                    var d = item.Value;
                    invoice.Lines.Add(new InvoiceLine
                    {
                        LineNo = i + 1,
                        Description = Str(d, "Description"),
                        ItemCode = Str(d, "ProductCode"),
                        ServiceDate = DateField(d, "Date"),
                        Quantity = Money(d, "Quantity"),
                        Uom = Str(d, "Unit", "UnitOfMeasure"),
                        UnitPrice = Money(d, "UnitPrice"),
                        AmountExGst = Money(d, "TotalAmount", "Amount"),
                        Gst = Money(d, "TaxAmount", "Tax"),
                        Confidence = item.Confidence,
                    });
                }
            }
        }

        return new EngineResult(Name, invoice, text, raw, sw.Elapsed, ConfidenceCalibrated: false);
    }

    private static ContentField? Find(IDictionary<string, ContentField> f, params string[] keys)
    {
        foreach (var k in keys)
            if (f.TryGetValue(k, out var v) && v is not null) return v;
        return null;
    }

    private static string? Str(IDictionary<string, ContentField> f, params string[] keys) => Find(f, keys) switch
    {
        null => null,
        ContentObjectField o => o.Value is null ? null : string.Join(" ", o.Value.Values.Select(v => v?.Value?.ToString()).Where(s => !string.IsNullOrWhiteSpace(s))),
        var v => v.Value?.ToString()?.Trim(),
    };

    private static DateOnly? DateField(IDictionary<string, ContentField> f, params string[] keys) => Find(f, keys)?.Value switch
    {
        DateTimeOffset d => Parse.Date(d),
        string s => Parse.Date(s),
        _ => null,
    };

    /// <summary>Numbers can be plain numbers or currency objects { Amount, CurrencyCode }.</summary>
    private static decimal? Money(IDictionary<string, ContentField> f, params string[] keys) => Find(f, keys) switch
    {
        ContentObjectField o when o.Value is not null => o.Value.TryGetValue("Amount", out var a) ? ToDecimal(a?.Value) : null,
        { } v => ToDecimal(v.Value),
        null => null,
    };

    private static decimal? ToDecimal(object? value) => value switch
    {
        double d => Parse.Decimal(d),
        long l => l,
        string s => Parse.Decimal(s),
        _ => null,
    };
}
