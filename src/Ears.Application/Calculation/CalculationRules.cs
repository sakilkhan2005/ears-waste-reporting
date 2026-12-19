using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ears.Application.Calculation;

/// <summary>
/// The Business-approved calculation parameters (config/calculation-rules.json). The calculation logic itself is
/// fixed, tested C# (WasteCalculator); only these values change, and every activity records the version it used.
/// </summary>
public sealed class CalculationRules
{
    public required string Version { get; init; }
    public string? Status { get; init; }
    public string? ApprovedBy { get; init; }
    public DateOnly? EffectiveFrom { get; init; }
    public string ReportingUnit { get; init; } = "kg";
    public List<BinWeight> BinWeights { get; init; } = [];
    public List<WasteStreamRule> WasteStreams { get; init; } = [];
    public List<ExclusionRule> ExcludedLines { get; init; } = [];

    /// <summary>True until someone is recorded as having approved this version.</summary>
    [JsonIgnore] public bool IsDraft => string.IsNullOrWhiteSpace(ApprovedBy);

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip };

    public static CalculationRules Load(string path) =>
        JsonSerializer.Deserialize<CalculationRules>(File.ReadAllText(path), Json) ?? throw new InvalidDataException($"Cannot read {path}");

    public BinWeight? FindBin(string? binSize)
    {
        if (string.IsNullOrWhiteSpace(binSize)) return null;
        var key = Normalise(binSize);
        return BinWeights.FirstOrDefault(b => Normalise(b.BinSize) == key || b.Aliases.Any(a => Normalise(a) == key));
    }

    private static string Normalise(string s) => s.Replace(" ", "").ToUpperInvariant();
}

public sealed class BinWeight
{
    public required string BinSize { get; init; }
    public decimal KgPerBin { get; init; }
    public List<string> Aliases { get; init; } = [];
    public string? Note { get; init; }
}

/// <summary>First rule whose words appear in the line description (and vendor, if given) decides the waste stream.</summary>
public sealed class WasteStreamRule
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Treatment { get; init; }
    public List<string> Match { get; init; } = [];
    public List<string> Vendors { get; init; } = [];
    public string? Note { get; init; }

    public bool Matches(string description, string? vendor) =>
        Match.Any(m => description.Contains(m, StringComparison.OrdinalIgnoreCase)) &&
        (Vendors.Count == 0 || (vendor is not null && Vendors.Any(v => vendor.Contains(v, StringComparison.OrdinalIgnoreCase))));
}

public sealed class ExclusionRule
{
    public required string Rule { get; init; }
    public required string Name { get; init; }
    public List<string> Match { get; init; } = [];
    public List<string> LineTypes { get; init; } = [];
}
