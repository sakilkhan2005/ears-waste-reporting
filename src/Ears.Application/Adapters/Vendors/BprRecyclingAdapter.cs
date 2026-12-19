using System.Text.RegularExpressions;
using Ears.Application.Text;
using Ears.Domain.Invoices;

namespace Ears.Application.Adapters.Vendors;

/// <summary>Bayside Paper Recovery (trading as BPR Recycling). One line per lift, with a fuel levy line per date.</summary>
public sealed class BprRecyclingAdapter : VendorAdapter
{
    public override string AdapterKey => "bpr-recycling";
    protected override string VendorName => "Bayside Paper Recovery Pty Ltd";
    protected override string? VendorAbn => "11222333401";

    protected override void Read(MarkdownDocument doc, StandardInvoice invoice)
    {
        invoice.InvoiceNumber = doc.Value("Invoice No");
        invoice.BillToName = doc.LinesAfter("Sold To", 1).FirstOrDefault();

        var header = doc.TablesWithColumns("Invoice Date", "Account").FirstOrDefault();
        if (header?.Body.FirstOrDefault() is { } h)
        {
            invoice.InvoiceDate = Date(h[header.Column("Invoice Date")]);
            invoice.VendorAccountNumber = Clean(h[header.Column("Account")]);
            invoice.PoNumber = Clean(h[header.Column("PO Number")]);
        }

        foreach (var table in doc.TablesWithColumns("Description", "Ext. Price"))
        {
            int desc = table.Column("Description"), price = table.Column("Ext. Price");
            foreach (var row in table.Body)
            {
                var text = Clean(row[desc]);
                if (text is null) continue;
                if (text.StartsWith("Site:", StringComparison.OrdinalIgnoreCase))
                {
                    invoice.SiteAddress ??= Regex.Replace(text, @"^Site:\s*[\d.]+\s*", "");
                    continue;
                }
                if (text.StartsWith("Site Total", StringComparison.OrdinalIgnoreCase)) continue;
                invoice.Lines.Add(new InvoiceLine { Page = table.Page, Description = text, AmountExGst = Amount(row[price]) });
            }
        }

        invoice.SubtotalExGst = doc.Money("Subtotal");
        invoice.Gst = doc.Money("Total GST");
        invoice.TotalIncGst = doc.Money("Total amount");
    }
}
