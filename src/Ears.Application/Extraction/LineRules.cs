using System.Globalization;
using System.Text.RegularExpressions;
using Ears.Domain.Invoices;

namespace Ears.Application.Extraction;

/// <summary>
/// Shared rules for invoice lines, used after a vendor adapter (or the generic engine) has produced the lines:
/// 1. classify each line (service, charge, note, subtotal) so only real waste services can become activities;
/// 2. pull quantities, weights and bin sizes that vendors write inside the description text.
/// The keyword lists are deliberately simple and visible; they move to configuration in the application build.
/// </summary>
public static partial class LineRules
{
    private static readonly string[] SubtotalWords = ["continued", "carried forward", "brought forward", "site total", "sub total", "subtotal", "page total"];

    private static readonly string[] NoteWords =
        ["service attempted", "site:", "site serviced", "purchase order", "changeover", "deliver to", "please note"];

    /// <summary>Charges are kept on the invoice and in totals, but never become an environmental activity.</summary>
    private static readonly string[] ChargeWords =
    [
        "fuel levy", "fuel surcharge", "levy", "surcharge", "transport charge", "transport", "washing", "wash",
        "rental", "hire", "admin", "fee", "certificate", "deliver", "delivery", "service declined", "declined",
        "exchange", "relocat", "minimum charge", "credit card",
    ];

    private static readonly HashSet<string> KnownUnits = ["BAG", "BAGS", "EA", "BIN", "BINS", "LIFT", "LIFTS", "KG", "T", "PALLET", "CAGE", "DRUM", "BOX", "TOTE"];

    public static LineType Classify(InvoiceLine line)
    {
        var d = (line.Description ?? string.Empty).ToLowerInvariant();
        if (SubtotalWords.Any(w => d.StartsWith(w) || d == w || d.StartsWith(w + " "))) return LineType.Subtotal;
        if (NoteWords.Any(d.Contains) && line.AmountExGst is null or 0m) return LineType.Note;
        if (ChargeWords.Any(d.Contains)) return LineType.Charge;
        if (line.AmountExGst is null && line.Quantity is null && line.WeightKg is null) return LineType.Note;
        return LineType.Service;
    }

    /// <summary>Fills quantity, unit, weight and bin size from the description when the columns did not have them.</summary>
    public static void Enrich(InvoiceLine line)
    {
        var d = line.Description ?? string.Empty;

        // "3 x BAG - Plastic", "2 x 1100G - Old Corrugated Cardboard", "3.00 x Clear 30M Bin (HL)"
        if (line.Quantity is null && CountRegex().Match(d) is { Success: true } count)
        {
            line.Quantity = Dec(count.Groups[1].Value);
            var token = count.Groups[2].Value.ToUpperInvariant();
            line.Uom ??= KnownUnits.Contains(token) || (token.Any(char.IsDigit) && token.Any(char.IsLetter)) ? token : "EA";
        }

        // "8.25 tonnes at $167.44 per tonne", "0.453 Metric Tons"
        if (TonnesRegex().Match(d) is { Success: true } tonnes && line.Quantity is null)
        {
            line.Quantity = Dec(tonnes.Groups[1].Value);
            line.Uom = "t";
        }

        // weight from the unit: tonnes -> kg, kg -> kg
        var uom = (line.Uom ?? string.Empty).Trim().ToLowerInvariant();
        if (line.WeightKg is null && line.Quantity is { } q)
        {
            if (uom is "t" or "tonne" or "tonnes" or "metric tons" or "metric ton" or "mt")
            {
                line.Uom = "t";
                line.WeightKg = q * 1000m;
            }
            else if (uom is "kg" or "kgs" or "kilogram" or "kilograms")
            {
                line.Uom = "KG";
                line.WeightKg = q;
            }
        }

        // bin size: "240L", "1100G" (1100 litre), "30M Bin" (30 cubic metres), "SIZE 1 BIN"
        if (line.BinSize is null && BinRegex().Match(d) is { Success: true } bin)
            line.BinSize = bin.Groups[1].Value.ToUpperInvariant().Replace(" ", "");

        // "4/08/2026 - Fuel Levy 8 %": a date at the start of the description is the service date
        if (line.ServiceDate is null && LeadingDateRegex().Match(d) is { Success: true } date)
            line.ServiceDate = Text.Parse.Date(date.Groups[1].Value);
    }

    /// <summary>Classify, enrich and renumber every line.</summary>
    public static void Apply(StandardInvoice invoice)
    {
        var n = 0;
        foreach (var line in invoice.Lines)
        {
            Enrich(line);
            line.LineType = Classify(line);
            line.LineNo = ++n;
        }
    }

    private static decimal Dec(string s) => decimal.Parse(s, NumberStyles.Number, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"(?:^|[\s-])(\d+(?:\.\d+)?)\s*x\s+([A-Za-z0-9]+)", RegexOptions.IgnoreCase)]
    private static partial Regex CountRegex();

    [GeneratedRegex(@"(\d*\.?\d+)\s*(?:tonnes?|metric\s+tons?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex TonnesRegex();

    [GeneratedRegex(@"\b(\d{2,4}\s?(?:L|G|M3|M)|SIZE\s*\d+)\b(?=.*\bBIN|\s*-)", RegexOptions.IgnoreCase)]
    private static partial Regex BinRegex();

    [GeneratedRegex(@"^\s*(\d{1,2}/\d{1,2}/\d{2,4})\s*-")]
    private static partial Regex LeadingDateRegex();
}
