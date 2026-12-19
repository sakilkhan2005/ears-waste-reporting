using System.Text.RegularExpressions;
using Ears.Application.Abstractions;
using Ears.Application.Extraction;
using Ears.Application.Text;
using Ears.Domain.Invoices;

namespace Ears.Application.Adapters;

/// <summary>
/// Base for Tier 1 vendor adapters. An adapter recognises its vendor by ABN (or name when the invoice has no ABN),
/// reads the engine's markdown (text + tables) with fixed rules for that vendor's layout, and falls back to the
/// engine's own fields for anything it could not read. Adapter output is deterministic and unit-tested.
/// </summary>
public abstract class VendorAdapter : IVendorAdapter
{
    public abstract string AdapterKey { get; }

    /// <summary>Legal vendor name written to the standard invoice.</summary>
    protected abstract string VendorName { get; }

    /// <summary>Vendor ABN (digits). Null when the vendor does not print one.</summary>
    protected abstract string? VendorAbn { get; }

    /// <summary>Name patterns used when no ABN is printed (all must appear in the first part of the document).</summary>
    protected virtual string[] NamePatterns => [];

    public virtual bool CanHandle(EngineResult result)
    {
        var text = result.Text ?? string.Empty;
        if (VendorAbn is { } abn && Regex.IsMatch(text, string.Join(@"\s?", abn.ToCharArray())))
            return true;
        var head = text.Length > 1500 ? text[..1500] : text;
        return NamePatterns.Length > 0 && NamePatterns.All(p => Regex.IsMatch(head, p, RegexOptions.IgnoreCase));
    }

    public StandardInvoice Map(EngineResult result)
    {
        var doc = MarkdownDocument.Parse(result.Text);
        var engine = result.Invoice;
        var invoice = new StandardInvoice
        {
            VendorName = VendorName,
            VendorAbn = VendorAbn,
            PageCount = engine.PageCount ?? doc.PageCount,
            Currency = "AUD",
        };

        Read(doc, invoice);

        // Anything the layout rules could not find falls back to the engine's generic fields.
        invoice.InvoiceNumber ??= engine.InvoiceNumber;
        invoice.InvoiceDate ??= engine.InvoiceDate;
        invoice.DueDate ??= engine.DueDate;
        invoice.BillToName ??= engine.BillToName;
        invoice.BillToAbn ??= engine.BillToAbn;
        invoice.VendorAccountNumber ??= engine.VendorAccountNumber;
        invoice.PoNumber ??= engine.PoNumber;
        invoice.SubtotalExGst ??= engine.SubtotalExGst;
        invoice.Gst ??= engine.Gst;
        invoice.TotalIncGst ??= engine.TotalIncGst;
        if (invoice.Lines.Count == 0) invoice.Lines.AddRange(engine.Lines);

        // derive the one missing total when the other two are known
        if (invoice is { SubtotalExGst: null, Gst: { } g, TotalIncGst: { } t }) invoice.SubtotalExGst = t - g;
        if (invoice is { Gst: null, SubtotalExGst: { } s1, TotalIncGst: { } t1 }) invoice.Gst = t1 - s1;
        if (invoice is { TotalIncGst: null, SubtotalExGst: { } s2, Gst: { } g2 }) invoice.TotalIncGst = s2 + g2;

        LineRules.Apply(invoice);
        return invoice;
    }

    /// <summary>Reads header fields and lines for this vendor's layout.</summary>
    protected abstract void Read(MarkdownDocument doc, StandardInvoice invoice);

    // ---- helpers shared by adapters ----

    protected static decimal? Amount(string? s) => Parse.Amount(s);
    protected static DateOnly? Date(string? s) => Parse.Date(s);

    protected static decimal? Number(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var m = Regex.Match(s, @"-?\d[\d,]*(?:\.\d+)?|-?\.\d+");
        return m.Success ? Parse.Decimal(m.Value) : null;
    }

    protected static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : Regex.Replace(s, @"\s+", " ").Trim();

    protected static string? Abn(string? s) => s is null ? null : Regex.Match(s, @"\d{2}\s?\d{3}\s?\d{3}\s?\d{3}") is { Success: true } m ? Parse.Digits(m.Value) : null;
}
