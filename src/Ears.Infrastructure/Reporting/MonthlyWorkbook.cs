using System.Globalization;
using ClosedXML.Excel;

namespace Ears.Infrastructure.Reporting;

/// <summary>
/// The Monthly GHG Activity Report workbook: Monthly Summary, Branch Summary, Vendor Summary,
/// Invoice Details, Calculation Details, Exceptions, Audit References.
/// </summary>
public static class MonthlyWorkbook
{
    public static readonly string[] SheetNames =
        ["Monthly Summary", "Branch Summary", "Vendor Summary", "Invoice Details", "Calculation Details", "Exceptions", "Audit References"];

    private const string KgFormat = "#,##0.0";
    private const string DateFormat = "dd/mm/yyyy";
    private static readonly XLColor HeaderFill = XLColor.FromHtml("#1F6F5C");
    private static readonly XLColor DraftFill = XLColor.FromHtml("#FFF2CC");

    public static string FileName(ReportData d) =>
        $"EARS_{d.CompanyCode ?? "GROUP"}_{d.Period}_{(d.Version is { } v ? $"v{v}" : "DRAFT")}.xlsx";

    public static byte[] Build(ReportData d)
    {
        using var wb = new XLWorkbook();
        wb.Properties.Title = $"Monthly GHG Activity Report {d.CompanyName} {d.Period}";
        wb.Properties.Author = "EARS";
        wb.Properties.Company = d.CompanyName;

        Summary(wb.AddWorksheet(SheetNames[0]), d);
        Branch(wb.AddWorksheet(SheetNames[1]), d);
        Vendor(wb.AddWorksheet(SheetNames[2]), d);
        Details(wb.AddWorksheet(SheetNames[3]), d);
        Calculation(wb.AddWorksheet(SheetNames[4]), d);
        Exceptions(wb.AddWorksheet(SheetNames[5]), d);
        Audit(wb.AddWorksheet(SheetNames[6]), d);
        foreach (var ws in wb.Worksheets)
        {
            // prints on A4 landscape, all columns on one page width, with the report name in the footer
            ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
            ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
            ws.PageSetup.FitToPages(1, 0);
            ws.PageSetup.Footer.Left.AddText(FileName(d));
            ws.PageSetup.Footer.Right.AddText("Page &P of &N");
        }

        using var stream = new MemoryStream();
        wb.SaveAs(stream);
        return stream.ToArray();
    }

    private static string MonthName(string period) =>
        DateTime.ParseExact(period + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("MMMM yyyy", CultureInfo.GetCultureInfo("en-AU"));

    private static void Summary(IXLWorksheet ws, ReportData d)
    {
        ws.Cell(1, 1).Value = "Monthly GHG Activity Report";
        ws.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(16);
        ws.Cell(2, 1).Value = $"{d.CompanyName} – {MonthName(d.Period)}";
        ws.Cell(2, 1).Style.Font.SetFontSize(13);

        var info = new List<(string, string)>
        {
            ("Report", d.StatusText),
            ("Calculation rules", d.RulesVersion + (d.RulesDraft ? " – DRAFT, not yet approved by the Business" : " – approved")),
            ("Generated", $"{d.GeneratedAt.ToOffset(TimeSpan.FromHours(10)):dd/MM/yyyy HH:mm} AEST by {d.GeneratedBy}"),
            ("Source", "Approved environmental activities only. Invoices awaiting approval are listed on the Exceptions sheet."),
            ("Invoices", $"{d.InvoicesApproved} approved, {d.InvoicesAwaiting} awaiting approval, {d.InvoicesRejected} rejected"),
        };
        var r = 4;
        foreach (var (k, v) in info)
        {
            ws.Cell(r, 1).Value = k;
            ws.Cell(r, 1).Style.Font.SetBold();
            ws.Cell(r, 2).Value = v;
            r++;
        }
        if (d.IsDraft || d.RulesDraft)
        {
            var banner = ws.Range(r, 1, r, 7).Merge();
            banner.Value = d.IsDraft ? "DRAFT – this month is not closed; figures may still change." : "Figures use DRAFT calculation rules.";
            banner.Style.Fill.SetBackgroundColor(DraftFill).Font.SetBold();
            r++;
        }
        r++;

        ws.Cell(r, 1).Value = "Waste";
        ws.Cell(r, 1).Style.Font.SetBold().Font.SetFontSize(12);
        r++;
        var rows = d.Activities
            .GroupBy(a => (a.WasteStream ?? "Unknown", a.Treatment ?? ""))
            .OrderBy(g => g.Key.Item1).ThenBy(g => g.Key.Item2)
            .Select(g => new object?[] { "Waste", g.Key.Item1, g.Key.Item2, g.Sum(a => a.Kg ?? 0), g.Where(a => a.IsEstimate).Sum(a => a.Kg ?? 0), g.Count(), g.Select(a => a.InvoiceId).Distinct().Count() })
            .ToList();
        var end = Table(ws, r, ["Activity type", "Waste stream", "Treatment", "Quantity (kg)", "Of which estimated (kg)", "Lines", "Invoices"], rows, [4, 5]);
        ws.Cell(end + 1, 1).Value = "Total";
        ws.Cell(end + 1, 4).Value = d.TotalKg;
        ws.Cell(end + 1, 5).Value = d.Activities.Where(a => a.IsEstimate).Sum(a => a.Kg ?? 0);
        ws.Range(end + 1, 1, end + 1, 7).Style.Font.SetBold().Border.SetTopBorder(XLBorderStyleValues.Thin);
        ws.Range(end + 1, 4, end + 1, 5).Style.NumberFormat.Format = KgFormat;

        ws.Cell(end + 3, 1).Value = "Water";
        ws.Cell(end + 3, 1).Style.Font.SetBold().Font.SetFontSize(12);
        ws.Cell(end + 4, 1).Value = "No water activities this month (water rules WT001–WT003 are not configured yet).";
        ws.Column(1).Width = 20;
        ws.Column(2).Width = 30;
        ws.Columns(3, 7).Width = 22;
    }

    private static void Branch(IXLWorksheet ws, ReportData d)
    {
        Note(ws, "Branch mapping is not configured yet, so activities are shown by the service site printed on the invoice.");
        var rows = d.Activities
            .GroupBy(a => (a.CompanyCode, a.Site ?? "(no site on invoice)", a.WasteStream ?? "Unknown", a.Treatment ?? ""))
            .OrderBy(g => g.Key.CompanyCode).ThenBy(g => g.Key.Item2).ThenBy(g => g.Key.Item3)
            .Select(g => new object?[] { g.Key.CompanyCode, g.Key.Item2, g.Key.Item3, g.Key.Item4, g.Sum(a => a.Kg ?? 0), g.Count() })
            .ToList();
        Table(ws, 3, ["Company", "Branch / site", "Waste stream", "Treatment", "Quantity (kg)", "Lines"], rows, [5], wide: [2]);
    }

    private static void Vendor(IXLWorksheet ws, ReportData d)
    {
        var rows = d.Activities
            .GroupBy(a => (a.CompanyCode, a.VendorName ?? "Unknown vendor", a.VendorAbn ?? "", a.WasteStream ?? "Unknown", a.Treatment ?? ""))
            .OrderBy(g => g.Key.CompanyCode).ThenBy(g => g.Key.Item2).ThenBy(g => g.Key.Item4)
            .Select(g => new object?[] { g.Key.CompanyCode, g.Key.Item2, g.Key.Item3, g.Key.Item4, g.Key.Item5, g.Sum(a => a.Kg ?? 0), g.Select(a => a.InvoiceId).Distinct().Count() })
            .ToList();
        Table(ws, 1, ["Company", "Vendor", "Vendor ABN", "Waste stream", "Treatment", "Quantity (kg)", "Invoices"], rows, [6]);
    }

    private static void Details(IXLWorksheet ws, ReportData d)
    {
        var rows = Ordered(d).Select(a => new object?[]
        {
            a.CompanyCode, a.VendorName, a.InvoiceNumber, a.InvoiceDate, a.ServiceDate, a.LineNo, a.Description,
            a.WasteStream, a.Treatment, a.Kg, a.IsEstimate ? "Estimate" : "Actual", a.Method,
        }).ToList();
        Table(ws, 1, ["Company", "Vendor", "Invoice", "Invoice date", "Service date", "Line", "Description", "Waste stream", "Treatment", "Quantity (kg)", "Actual / estimate", "Method"],
            rows, [10], dates: [4, 5], wide: [7]);
    }

    private static void Calculation(IXLWorksheet ws, ReportData d)
    {
        var rows = Ordered(d).Select(a => new object?[]
        {
            a.InvoiceNumber, a.LineNo, a.Description, a.Quantity, a.Uom, a.BinSize, a.InvoiceWeightKg, a.Method, a.Factor, a.Kg, a.Basis, a.RulesVersion,
        }).ToList();
        Table(ws, 1, ["Invoice", "Line", "Description", "Original quantity", "Unit", "Bin size", "Weight on invoice (kg)", "Method", "Factor", "Calculated (kg)", "How it was calculated", "Rules version"],
            rows, [7, 10], wide: [3, 11]);
        ws.Column(4).Style.NumberFormat.Format = "#,##0.###";
        ws.Column(9).Style.NumberFormat.Format = "#,##0.####";
    }

    private static void Exceptions(IXLWorksheet ws, ReportData d)
    {
        var rows = d.Exceptions.Select(e => new object?[] { e.Type, e.CompanyCode, e.VendorName, e.InvoiceNumber, e.LineNo, e.Description, e.Status, e.Detail }).ToList();
        if (rows.Count == 0) rows.Add(["None", null, null, null, null, null, null, "No outstanding or excluded records."]);
        Table(ws, 1, ["Type", "Company", "Vendor", "Invoice", "Line", "Description", "Status", "Detail"], rows, [], wide: [6, 8]);
    }

    private static void Audit(IXLWorksheet ws, ReportData d)
    {
        var report = d.Version is { } v ? $"{d.CompanyCode ?? "GROUP"} {d.Period} v{v}" : $"{d.CompanyCode ?? "GROUP"} {d.Period} DRAFT";
        var rows = Ordered(d).Select(a => new object?[]
        {
            a.ActivityId.ToString(), a.InvoiceId.ToString(), a.InvoiceNumber, a.FileName, a.FileSha256, a.Page, a.LineNo, a.Engine,
            a.ExtractedAt.UtcDateTime, a.ApprovedBy, a.ApprovedAt?.UtcDateTime, a.ApprovalNote, a.RulesVersion, report,
        }).ToList();
        Table(ws, 1, ["Activity ID", "Invoice ID", "Invoice", "Source PDF", "PDF SHA-256", "Page", "Line", "Read by", "Extracted (UTC)", "Approved by", "Approved (UTC)", "Approval note", "Rules version", "Included in report"],
            rows, [], dates: [9, 11]);
        ws.Column(9).Style.NumberFormat.Format = "dd/mm/yyyy hh:mm";
        ws.Column(11).Style.NumberFormat.Format = "dd/mm/yyyy hh:mm";
    }

    private static IEnumerable<ReportActivity> Ordered(ReportData d) =>
        d.Activities.OrderBy(a => a.CompanyCode).ThenBy(a => a.VendorName).ThenBy(a => a.InvoiceNumber).ThenBy(a => a.LineNo);

    private static void Note(IXLWorksheet ws, string text)
    {
        ws.Cell(1, 1).Value = text;
        ws.Cell(1, 1).Style.Font.SetItalic().Font.SetFontColor(XLColor.FromHtml("#5F6B7A"));
    }

    /// <summary>Writes a header row and data rows; returns the last row used.</summary>
    private static int Table(IXLWorksheet ws, int top, string[] headers, List<object?[]> rows, int[] kgColumns, int[]? dates = null, int[]? wide = null)
    {
        for (var c = 0; c < headers.Length; c++) ws.Cell(top, c + 1).Value = headers[c];
        var header = ws.Range(top, 1, top, headers.Length);
        header.Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(HeaderFill).Alignment.SetWrapText();

        var r = top;
        foreach (var row in rows)
        {
            r++;
            for (var c = 0; c < row.Length; c++) ws.Cell(r, c + 1).Value = ToCell(row[c]);
        }
        foreach (var c in kgColumns) ws.Range(top + 1, c, Math.Max(r, top + 1), c).Style.NumberFormat.Format = KgFormat;
        foreach (var c in dates ?? []) ws.Range(top + 1, c, Math.Max(r, top + 1), c).Style.NumberFormat.Format = DateFormat;

        if (rows.Count > 0) ws.Range(top, 1, r, headers.Length).SetAutoFilter();
        ws.SheetView.FreezeRows(top);
        for (var c = 1; c <= headers.Length; c++)
        {
            ws.Column(c).AdjustToContents(top, Math.Min(r, top + 500));
            ws.Column(c).Width = Math.Clamp(ws.Column(c).Width, 10, (wide ?? []).Contains(c) ? 60 : 28);
        }
        foreach (var c in wide ?? []) ws.Column(c).Style.Alignment.SetWrapText();
        return r;
    }

    private static XLCellValue ToCell(object? v) => v switch
    {
        null => Blank.Value,
        string s => s,
        decimal m => m,
        int i => i,
        bool b => b,
        DateOnly d => d.ToDateTime(TimeOnly.MinValue),
        DateTime t => t,
        _ => v.ToString(),
    };
}
