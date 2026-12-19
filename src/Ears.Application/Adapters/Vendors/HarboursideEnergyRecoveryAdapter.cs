using System.Text.RegularExpressions;
using Ears.Application.Text;
using Ears.Domain.Invoices;

namespace Ears.Application.Adapters.Vendors;

/// <summary>Harbourside Energy Recovery (waste-to-energy). One monthly disposal line written as "N tonnes at $X per tonne".</summary>
public sealed class HarboursideEnergyRecoveryAdapter : VendorAdapter
{
    public override string AdapterKey => "harbourside-energy-recovery";
    protected override string VendorName => "Harbourside Energy Recovery";
    protected override string? VendorAbn => "55666777805";

    protected override void Read(MarkdownDocument doc, StandardInvoice invoice)
    {
        invoice.InvoiceNumber = doc.Value("Invoice No");
        invoice.InvoiceDate = doc.Date("Invoice Date");
        invoice.DueDate = doc.Date("Due Date");

        // Bill-to block follows the "TAX INVOICE" title: name, then "ABN ...".
        var title = doc.Lines.ToList().FindIndex(l => l.Equals("TAX INVOICE", StringComparison.OrdinalIgnoreCase));
        if (title >= 0 && title + 1 < doc.Lines.Count)
        {
            invoice.BillToName = doc.Lines[title + 1];
            invoice.BillToAbn = doc.Lines.Skip(title + 1).Take(3).Select(Abn).FirstOrDefault(a => a is not null);
        }

        foreach (var table in doc.TablesWithColumns("DESCRIPTION", "AMOUNT"))
        {
            int desc = table.Column("DESCRIPTION"), amount = table.Column("AMOUNT");
            foreach (var row in table.Body)
            {
                var text = Clean(row[desc]);
                if (text is null) continue;
                if (Regex.Match(text, @"^Purchase Order:\s*(\S+)", RegexOptions.IgnoreCase) is { Success: true } po)
                {
                    invoice.PoNumber = po.Groups[1].Value;
                    continue;
                }
                var line = new InvoiceLine { Page = table.Page, Description = text, AmountExGst = Amount(row[amount]) };
                if (Regex.Match(text, @"at\s*\$?([\d,.]+)\s*per\s*tonne", RegexOptions.IgnoreCase) is { Success: true } rate)
                    line.UnitPrice = Parse.Decimal(rate.Groups[1].Value);
                invoice.Lines.Add(line);
            }
        }

        invoice.SubtotalExGst = doc.Money("Invoice Amount");
        invoice.Gst = doc.Money("Plus GST");
        invoice.TotalIncGst = doc.Money("Total Including GST");
    }
}
