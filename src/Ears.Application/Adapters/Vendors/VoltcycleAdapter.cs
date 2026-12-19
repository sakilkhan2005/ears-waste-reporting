using System.Text.RegularExpressions;
using Ears.Application.Text;
using Ears.Domain.Invoices;

namespace Ears.Application.Adapters.Vendors;

/// <summary>
/// Voltcycle (e-waste and batteries). Lines carry an item code; rows without one are notes
/// (changeover date, bins, site serviced) that belong to the invoice, not separate services.
/// </summary>
public sealed class VoltcycleAdapter : VendorAdapter
{
    public override string AdapterKey => "voltcycle";
    protected override string VendorName => "Voltcycle Pty Ltd";
    protected override string? VendorAbn => "44555666704";

    protected override void Read(MarkdownDocument doc, StandardInvoice invoice)
    {
        invoice.InvoiceNumber = Regex.Match(doc.PlainText, @"Tax Invoice No\.?\s*(\w+)", RegexOptions.IgnoreCase) is { Success: true } no ? no.Groups[1].Value : null;
        invoice.VendorAccountNumber = doc.Value("Customer code");
        invoice.BillToName = doc.LinesAfter("Customer code", 2).Skip(1).FirstOrDefault();

        var header = doc.TablesWithColumns("DATE", "Customer Order Number").FirstOrDefault();
        if (header?.Body.FirstOrDefault() is { } h)
        {
            invoice.InvoiceDate = Date(h[header.Column("DATE")]);
            var refs = h[header.Column("Customer Order Number")].Split('\n');
            invoice.PoNumber = Clean(Regex.Replace(refs[0], @"^PO#?\s*", "", RegexOptions.IgnoreCase));
        }

        var notes = new List<string>();
        foreach (var table in doc.TablesWithColumns("Item Code", "Description"))
        {
            int code = table.Column("Item Code"), desc = table.Column("Description"), qty = table.Column("Quantity");
            int per = table.Column("Per"), price = table.Column("Price"), value = table.Column("Value");
            foreach (var row in table.Body)
            {
                var text = Clean(row[desc]);
                if (text is null) continue;
                if (Clean(row[code]) is null)
                {
                    notes.Add(text);
                    continue;
                }
                invoice.Lines.Add(new InvoiceLine
                {
                    Page = table.Page,
                    ItemCode = Clean(row[code]),
                    Description = text,
                    ServiceDate = invoice.InvoiceDate,
                    Quantity = Number(row[qty]),
                    Uom = Clean(row[per]),
                    UnitPrice = Amount(row[price]),
                    AmountExGst = Amount(row[value]),
                });
            }
        }
        var site = notes.SkipWhile(n => !n.StartsWith("SITE SERVICED", StringComparison.OrdinalIgnoreCase)).Skip(1).FirstOrDefault();
        invoice.SiteAddress = site;

        invoice.SubtotalExGst = doc.Money("SubTotal");
        invoice.Gst = doc.Money("GST");
        invoice.TotalIncGst = doc.Money("Invoice Total (inc)", "Invoice Total");
    }
}
