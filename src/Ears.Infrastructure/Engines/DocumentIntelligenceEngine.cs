using System.Diagnostics;
using Azure;
using Azure.AI.DocumentIntelligence;
using Azure.Identity;
using Ears.Application.Abstractions;
using Ears.Application.Text;
using Ears.Domain.Invoices;
using Ears.Infrastructure.Configuration;

namespace Ears.Infrastructure.Engines;

/// <summary>Azure AI Document Intelligence (prebuilt-invoice by default; prebuilt-layout also works for text/tables).</summary>
public sealed class DocumentIntelligenceEngine : IDocumentAnalysisEngine
{
    private readonly DocumentIntelligenceClient _client;
    private readonly string _modelId;

    public DocumentIntelligenceEngine(DocumentIntelligenceOptions options)
    {
        var endpoint = new Uri(options.Endpoint ?? throw new ArgumentException("DocumentIntelligence:Endpoint is required."));
        _client = string.IsNullOrWhiteSpace(options.Key)
            ? new DocumentIntelligenceClient(endpoint, new DefaultAzureCredential())
            : new DocumentIntelligenceClient(endpoint, new AzureKeyCredential(options.Key));
        _modelId = options.ModelId;
    }

    public string Name => $"DocumentIntelligence:{_modelId}";

    public async Task<EngineResult> AnalyzeAsync(byte[] pdf, CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();
        // Markdown output keeps tables as HTML, so the same vendor adapters work on Document Intelligence and Content Understanding.
        var options = new AnalyzeDocumentOptions(_modelId, BinaryData.FromBytes(pdf)) { OutputContentFormat = DocumentContentFormat.Markdown };
        var operation = await _client.AnalyzeDocumentAsync(WaitUntil.Completed, options, cancellationToken);
        var result = operation.Value;
        var raw = operation.GetRawResponse().Content.ToString();

        var invoice = new StandardInvoice { PageCount = result.Pages?.Count };
        var doc = result.Documents?.FirstOrDefault();
        if (doc is not null)
        {
            var f = doc.Fields;
            invoice.VendorName = Str(f, "VendorName");
            invoice.VendorAbn = Parse.Digits(Str(f, "VendorTaxId"));
            invoice.BillToName = Str(f, "CustomerName") ?? Str(f, "BillingAddressRecipient");
            invoice.BillToAbn = Parse.Digits(Str(f, "CustomerTaxId"));
            invoice.VendorAccountNumber = Str(f, "CustomerId");
            invoice.InvoiceNumber = Str(f, "InvoiceId");
            invoice.InvoiceDate = DateField(f, "InvoiceDate");
            invoice.DueDate = DateField(f, "DueDate");
            invoice.PoNumber = Str(f, "PurchaseOrder");
            invoice.SubtotalExGst = Money(f, "SubTotal");
            invoice.Gst = Money(f, "TotalTax");
            invoice.TotalIncGst = Money(f, "InvoiceTotal");
            foreach (var key in new[] { "VendorName", "CustomerName", "InvoiceId", "InvoiceDate", "SubTotal", "TotalTax", "InvoiceTotal" })
                if (f.TryGetValue(key, out var field) && field.Confidence is { } c) invoice.FieldConfidence[key] = c;

            if (f.TryGetValue("Items", out var items) && items.ValueList is { } list)
            {
                var n = 0;
                foreach (var item in list)
                {
                    var d = item.ValueDictionary;
                    if (d is null) continue;
                    invoice.Lines.Add(new InvoiceLine
                    {
                        LineNo = ++n,
                        Page = item.BoundingRegions is { Count: > 0 } regions ? regions[0].PageNumber : null,
                        Description = Str(d, "Description"),
                        ItemCode = Str(d, "ProductCode"),
                        ServiceDate = DateField(d, "Date"),
                        Quantity = Num(d, "Quantity"),
                        Uom = Str(d, "Unit"),
                        UnitPrice = Money(d, "UnitPrice"),
                        AmountExGst = Money(d, "Amount"),
                        Gst = Money(d, "Tax"),
                        Confidence = item.Confidence,
                    });
                }
            }
        }

        return new EngineResult(Name, invoice, result.Content ?? string.Empty, raw, sw.Elapsed);
    }

    private static string? Str(IReadOnlyDictionary<string, DocumentField> f, string key) =>
        f.TryGetValue(key, out var v) ? (v.ValueString ?? v.Content)?.Trim() : null;

    private static DateOnly? DateField(IReadOnlyDictionary<string, DocumentField> f, string key) =>
        f.TryGetValue(key, out var v) ? Parse.Date(v.ValueDate) ?? Parse.Date(v.Content) : null;

    private static decimal? Money(IReadOnlyDictionary<string, DocumentField> f, string key) =>
        f.TryGetValue(key, out var v) ? Parse.Decimal(v.ValueCurrency?.Amount) ?? Parse.Decimal(v.ValueDouble) ?? Parse.Decimal(v.Content) : null;

    private static decimal? Num(IReadOnlyDictionary<string, DocumentField> f, string key) =>
        f.TryGetValue(key, out var v) ? Parse.Decimal(v.ValueDouble) ?? Parse.Decimal(v.Content) : null;
}
