using System.Text.RegularExpressions;
using Ears.Application.Text;
using Ears.Domain.Invoices;

namespace Ears.Application.Adapters.Vendors;

/// <summary>
/// Northgate Waste Pty Ltd (solid waste). Page 1 is a summary; service lines start on page 2 with
/// Date | Service Details | Reference | Amount | GST | Total. "Service Attempted" rows carry no amount.
/// </summary>
public sealed class NorthgateAdapter : VendorAdapter
{
    public override string AdapterKey => "northgate";
    protected override string VendorName => "Northgate Waste Pty Ltd";
    protected override string? VendorAbn => "33444555603";

    protected override void Read(MarkdownDocument doc, StandardInvoice invoice)
    {
        invoice.InvoiceNumber = doc.Value("Invoice Number");
        invoice.InvoiceDate = doc.Date("Invoice Date");
        invoice.VendorAccountNumber = doc.Value("Customer Number");
        invoice.PoNumber = Clean(doc.Value("P/O Number")) is { } po && Regex.IsMatch(po, @"\d") ? po : null;
        invoice.DueDate = doc.Date("Date Due");

        // Bill-to is the first line of the address block printed before "Site Name:".
        var siteIndex = doc.Lines.ToList().FindIndex(l => l.StartsWith("Site Name", StringComparison.OrdinalIgnoreCase));
        if (siteIndex > 0)
        {
            var block = doc.Lines.Take(siteIndex).SkipWhile(l => !Regex.IsMatch(l, @"\b(Pty|Ltd|Limited)\b", RegexOptions.IgnoreCase)).ToList();
            invoice.BillToName = block.FirstOrDefault();
        }
        var site = doc.LinesAfter("Site Details", 2);
        if (site.Count > 0) invoice.SiteAddress = string.Join(", ", site);

        foreach (var table in doc.TablesWithColumns("Service Details", "Amount"))
        {
            int date = table.Column("Date"), desc = table.Column("Service Details"), reference = table.Column("Reference");
            int amount = table.Column("Amount"), gst = table.Column("GST"), total = table.Column("Total");
            foreach (var row in table.Body)
            {
                var text = Clean(row[desc]);
                if (text is null) continue;
                invoice.Lines.Add(new InvoiceLine
                {
                    Page = table.Page,
                    ServiceDate = Date(row[date]),
                    Description = text,
                    CustomerRef = Clean(row[reference]),
                    AmountExGst = Amount(row[amount]),
                    Gst = Amount(row[gst]),
                    AmountIncGst = Amount(row[total]),
                });
            }
        }

        invoice.SubtotalExGst = doc.Money("Invoice Charges");
        invoice.Gst = doc.Money("GST");
        invoice.TotalIncGst = doc.Money("Total - if paid by due date", "Total Due if paid by due date");
    }
}
