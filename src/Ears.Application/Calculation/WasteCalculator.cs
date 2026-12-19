using Ears.Domain.Invoices;

namespace Ears.Application.Calculation;

/// <summary>Calculation methods W001–W003 and exclusions EX001–EX002 (see docs/05-calculation-rules.md).</summary>
public static class Methods
{
    public const string DirectKg = "W001";       // weighed kg on the invoice
    public const string BinBased = "W002";       // bins × kg per bin (estimate)
    public const string DirectTonnes = "W003";   // tonnes on the invoice × 1,000
    public const string LandfillLevy = "EX001";  // levy linked to a waste line – no extra weight
    public const string NonActivity = "EX002";   // charge / note / subtotal – not an activity
}

/// <summary>One invoice line's result: either an activity in kg, or an exclusion, or a problem.</summary>
public sealed record LineCalculation(
    int LineNo,
    string Method,
    bool IsActivity,
    decimal? QuantityKg,
    string? WasteStreamId,
    string? WasteStream,
    string? Treatment,
    bool IsEstimate,
    string Basis,
    string? Problem,
    decimal? Factor = null);

public sealed record InvoiceCalculation(string RulesVersion, IReadOnlyList<LineCalculation> Lines)
{
    public decimal TotalKg => Lines.Where(l => l.IsActivity).Sum(l => l.QuantityKg ?? 0m);
    public IEnumerable<string> Problems => Lines.Where(l => l.Problem is not null).Select(l => $"Line {l.LineNo}: {l.Problem}");
}

/// <summary>
/// Turns invoice lines into waste activities in kg, with fixed precedence:
/// 1. weighed kg on the invoice (W001); 2. tonnes on the invoice (W003); 3. bin count × approved kg per bin (W002).
/// Charges, notes and levies are excluded (EX001/EX002) but kept on the invoice. A service line that cannot be
/// calculated, or whose waste stream is unknown, is reported as a problem so the invoice goes to review –
/// nothing is guessed.
/// </summary>
public sealed class WasteCalculator(CalculationRules rules)
{
    public CalculationRules Rules => rules;

    public InvoiceCalculation Calculate(string? vendorName, IEnumerable<InvoiceLine> lines) =>
        new(rules.Version, lines.Select(l => CalculateLine(vendorName, l)).ToList());

    public LineCalculation CalculateLine(string? vendorName, InvoiceLine line)
    {
        var description = line.Description ?? string.Empty;
        var credit = line.AmountExGst < 0 ? -1m : 1m; // credit notes reverse the activity

        var levy = rules.ExcludedLines.FirstOrDefault(r => r.Match.Any(m => description.Contains(m, StringComparison.OrdinalIgnoreCase)));
        if (levy is not null) return Excluded(line, levy.Rule, levy.Name);
        var byType = rules.ExcludedLines.FirstOrDefault(r => r.LineTypes.Contains(line.LineType.ToString(), StringComparer.OrdinalIgnoreCase));
        if (byType is not null) return Excluded(line, byType.Rule, $"{byType.Name} ({line.LineType})");

        var stream = rules.WasteStreams.FirstOrDefault(s => s.Matches(description, vendorName));
        string? problem = stream is null ? $"No waste stream rule matches \"{description}\"." : null;

        // 1. weighed kg
        if (line.WeightKg is { } kg && !IsTonnes(line.Uom))
            return Activity(line, Methods.DirectKg, credit * kg, stream, false, $"{kg:0.###} kg weighed (invoice)", problem, 1m);

        // 2. tonnes
        if (IsTonnes(line.Uom) && line.Quantity is { } tonnes)
            return Activity(line, Methods.DirectTonnes, credit * tonnes * 1000m, stream, false, $"{tonnes:0.###} t × 1,000", problem, 1000m);

        // 3. bins × approved weight
        if (line.Quantity is { } count && line.BinSize is { } size)
        {
            if (rules.FindBin(size) is { } bin)
                return Activity(line, Methods.BinBased, credit * count * bin.KgPerBin, stream, true,
                    $"{count:0.##} × {bin.BinSize} × {bin.KgPerBin:0.##} kg/bin (rules {rules.Version})", problem, bin.KgPerBin);
            return Activity(line, Methods.BinBased, null, stream, true, $"{count:0.##} × {size}",
                Join(problem, $"No approved bin weight for bin size \"{size}\"."));
        }
        if (line.Quantity is { } bags && line.Uom is { } unit && rules.FindBin(unit) is { } container)
            return Activity(line, Methods.BinBased, credit * bags * container.KgPerBin, stream, true,
                $"{bags:0.##} × {container.BinSize} × {container.KgPerBin:0.##} kg (rules {rules.Version})", problem, container.KgPerBin);

        return Activity(line, Methods.BinBased, null, stream, true, "no weight, tonnes or bin size on the line",
            Join(problem, "Service line has no weight, tonnes or bin size, so kg cannot be calculated."));
    }

    private static bool IsTonnes(string? uom) => uom is not null && uom.Trim().ToLowerInvariant() is "t" or "tonne" or "tonnes" or "metric tons";

    private static string? Join(string? a, string b) => a is null ? b : $"{a} {b}";

    private static LineCalculation Excluded(InvoiceLine line, string rule, string why) =>
        new(line.LineNo, rule, false, null, null, null, null, false, why, null);

    private static LineCalculation Activity(InvoiceLine line, string method, decimal? kg, WasteStreamRule? stream, bool estimate, string basis, string? problem, decimal? factor = null) =>
        new(line.LineNo, method, true, kg is { } v ? Math.Round(v, 3) : null, stream?.Id, stream?.Name, stream?.Treatment, estimate, basis, problem, factor);
}
