using System.Text.RegularExpressions;
using Ears.Application.Text;
using Ears.Domain.Invoices;

namespace Ears.Application.Adapters.Vendors;

/// <summary>
/// Riverbend Waste. No ABN printed, so it is recognised by name. Lines show amounts excluding GST, GST and
/// including GST; the ex-GST amount is the one that adds up to the subtotal. The bill-to block can name more than
/// one group company, so it is read in full and left for the company resolver to judge.
/// </summary>
public sealed class RiverbendWasteAdapter : VendorAdapter
{
    public override string AdapterKey => "riverbend-waste";
    protected override string VendorName => "Riverbend Waste";
    protected override string? VendorAbn => null;
    protected override string[] NamePatterns => [@"\bRIVERBEND\b", @"\bWASTE\b", @"TAX INVOICE"];

    protected override void Read(MarkdownDocument doc, StandardInvoice invoice)
    {
        var title = doc.Lines.ToList().FindIndex(l => l.Equals("TAX INVOICE", StringComparison.OrdinalIgnoreCase));
        if (title >= 0 && title + 1 < doc.Lines.Count && Regex.IsMatch(doc.Lines[title + 1], @"^\d{4,}$"))
            invoice.InvoiceNumber = doc.Lines[title + 1];

        // BILL TO: name lines until the postal address starts
        var billTo = doc.LinesAfter("BILL TO", 6)
            .TakeWhile(l => !Regex.IsMatch(l, @"^(PO BOX|GPO|LOCKED BAG|\d)", RegexOptions.IgnoreCase) && !l.StartsWith("YOUR CONTACT", StringComparison.OrdinalIgnoreCase))
            .ToList();
        invoice.BillToName = billTo.Count > 0 ? string.Join(" ", billTo) : null;

        var header = doc.TablesWithColumns("Customer No", "Document Date").FirstOrDefault();
        if (header?.Body.FirstOrDefault() is { } h)
        {
            invoice.VendorAccountNumber = Clean(h[header.Column("Customer No")]);
            invoice.InvoiceDate = Date(h[header.Column("Document Date")]);
            invoice.PoNumber = Clean(h[header.Column("Customer PO")]);
        }

        var address = new List<string>();
        foreach (var table in doc.TablesWithColumns("Description", "Amount Excl"))
        {
            int desc = table.Column("Description"), date = table.Column("TASK DATE"), qty = table.Column("Quantity");
            int unit = table.Column("Unit Price"), ex = table.Column("Amount Excl"), gst = table.Column("GST Amount"), inc = table.Column("Amount Incl");
            if (date < 0) date = table.Column("PO No");
            foreach (var row in table.Body)
            {
                var text = Clean(row[desc]);
                if (text is null) continue;
                var amount = Amount(row[ex]);
                if (amount is null && Amount(row[inc]) is null)
                {
                    address.Add(text); // site name / address rows
                    continue;
                }
                var qtyParts = (Clean(row[qty]) ?? "").Split(' ', 2);
                invoice.Lines.Add(new InvoiceLine
                {
                    Page = table.Page,
                    Description = text,
                    ServiceDate = Date(row[date].Split('\n').Last()),
                    Quantity = Number(qtyParts[0]),
                    Uom = qtyParts.Length > 1 ? qtyParts[1] : null,
                    UnitPrice = Amount(row[unit]),
                    AmountExGst = amount,
                    Gst = Amount(row[gst]),
                    AmountIncGst = Amount(row[inc]),
                });
            }
        }
        if (address.Count > 0) invoice.SiteAddress = string.Join(", ", address);

        invoice.SubtotalExGst = doc.Money("Total AUD Excl. GST");
        invoice.Gst = doc.Money("10% GST", "GST");
        invoice.TotalIncGst = doc.Money("Total AUD Incl. GST");
    }
}
