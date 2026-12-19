using System.Text.RegularExpressions;
using Ears.Application.Text;
using Ears.Domain.Invoices;

namespace Ears.Application.Adapters.Vendors;

/// <summary>Summit Thermal Solutions (thermal treatment). Lines are waste streams with weights in metric tons.</summary>
public sealed class SummitThermalAdapter : VendorAdapter
{
    public override string AdapterKey => "summit-thermal";
    protected override string VendorName => "Summit Thermal Solutions Pty Ltd";
    protected override string? VendorAbn => "66777888906";

    protected override void Read(MarkdownDocument doc, StandardInvoice invoice)
    {
        invoice.InvoiceNumber = doc.Value("INVOICE #");
        invoice.InvoiceDate = doc.Date("DATE");
        invoice.PoNumber = Clean(doc.Value("CUSTOMER PO"));
        invoice.DueDate = doc.Date("Payment Due");

        // "BILL" / "TO:" may be split over two lines
        var to = doc.Lines.ToList().FindIndex(l => Regex.IsMatch(l, @"^(BILL\s*)?TO:?$", RegexOptions.IgnoreCase));
        if (to >= 0 && to + 1 < doc.Lines.Count) invoice.BillToName = doc.Lines[to + 1];

        foreach (var table in doc.TablesWithColumns("DESCRIPTION", "QTY", "AMOUNT"))
        {
            int desc = table.Column("DESCRIPTION"), qty = table.Column("QTY"), unit = table.Column("UNIT");
            int price = table.Column("UNIT PRICE"), amount = table.Column("AMOUNT");
            if (unit == price) unit = -1;
            foreach (var row in table.Body)
            {
                var text = Clean(row[desc]);
                if (text is null) continue;
                invoice.Lines.Add(new InvoiceLine
                {
                    Page = table.Page,
                    Description = text,
                    Quantity = Number(row[qty]),
                    Uom = Clean(row[unit]),
                    UnitPrice = Amount(row[price]),
                    AmountExGst = Amount(row[amount]),
                });
            }
        }

        invoice.SubtotalExGst = doc.Money("Subtotal");
        invoice.Gst = doc.Money("GST");
        invoice.TotalIncGst = doc.Money("Total");
    }
}
