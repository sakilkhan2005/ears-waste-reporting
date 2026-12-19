using Ears.Application.Text;
using Ears.Domain.Invoices;

namespace Ears.Application.Adapters.Vendors;

/// <summary>
/// Northgate Medical (healthcare waste). Multi-page; each page repeats the header and starts/ends with a
/// "Continued..." carried-forward row, which is not a line. Columns:
/// CUST REF | SERVICE DATE | DESCRIPTION | SALES ORDER NO | QTY | (unit) | KG | AMOUNT excl. GST.
/// </summary>
public sealed class NorthgateMedicalAdapter : VendorAdapter
{
    public override string AdapterKey => "northgate-medical";
    protected override string VendorName => "Northgate Medical Services Pty Ltd";
    protected override string? VendorAbn => "22333444502";

    protected override void Read(MarkdownDocument doc, StandardInvoice invoice)
    {
        invoice.InvoiceNumber = doc.Value("Invoice No");
        invoice.InvoiceDate = doc.Date("Invoice Date");
        invoice.VendorAccountNumber = doc.Value("Customer No");
        invoice.DueDate = doc.Date("DUE DATE");

        var billTo = doc.LinesAfter("BILL TO", 2);
        if (billTo.Count > 0 && billTo[0].StartsWith("ACCOUNTS PAYABLE", StringComparison.OrdinalIgnoreCase))
            billTo = doc.LinesAfter("BILL TO ACCOUNTS PAYABLE", 2);
        invoice.BillToName = billTo.Count > 0 ? string.Join(" ", billTo) : null;

        foreach (var table in doc.TablesWithColumns("CUST REF", "DESCRIPTION"))
        {
            int reference = table.Column("CUST REF"), date = table.Column("SERVICE DATE"), desc = table.Column("DESCRIPTION");
            int order = table.Column("SALES ORDER"), qty = table.Column("QTY"), kg = table.Column("KG"), amount = table.Column("AMOUNT");
            foreach (var row in table.Body)
            {
                var text = Clean(row[desc]);
                if (text is null || text.StartsWith("Continued", StringComparison.OrdinalIgnoreCase)) continue;
                invoice.Lines.Add(new InvoiceLine
                {
                    Page = table.Page,
                    CustomerRef = Clean(row[reference]),
                    ServiceDate = Date(row[date]),
                    Description = text,
                    SalesOrder = Clean(row[order]),
                    Quantity = Number(row[qty]),
                    Uom = Clean(row[qty + 1]) ?? "EA",
                    WeightKg = Number(row[kg]),
                    AmountExGst = Amount(row[amount]),
                });
            }
        }

        invoice.SubtotalExGst = doc.Money("Total AUD Excl. GST");
        invoice.Gst = doc.Money("GST");
        invoice.TotalIncGst = doc.Money("Total AUD Incl. GST");
    }
}
