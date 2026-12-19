using System.Globalization;
using System.Text.RegularExpressions;

namespace Ears.Application.Text;

public static class Parse
{
    public static decimal? Decimal(double? d) => d is { } v ? Math.Round((decimal)v, 4) : null;

    public static decimal? Decimal(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var clean = Regex.Replace(s, @"[^0-9.\-]", "");
        return decimal.TryParse(clean, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    /// <summary>Strict amount: only text that looks like money ("$1,025.96", "AUD 1,381.38", "(12.50)", "-3.60").</summary>
    public static decimal? Amount(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var m = Regex.Match(s.Trim(), @"^(\()?\s*(-)?\s*(?:AUD)?\s*\$?\s*(-)?([0-9][0-9,]*(?:\.[0-9]+)?|\.[0-9]+)\s*(\))?$", RegexOptions.IgnoreCase);
        if (!m.Success) return null;
        var value = decimal.Parse(m.Groups[4].Value.Replace(",", ""), NumberStyles.Number, CultureInfo.InvariantCulture);
        return m.Groups[1].Success || m.Groups[2].Success || m.Groups[3].Success ? -value : value;
    }

    public static DateOnly? Date(DateTimeOffset? d) => d is { } v ? DateOnly.FromDateTime(v.Date) : null;

    /// <summary>Australian invoices: day first. Accepts 31/01/26, 10.09.26, 31 MAY 26, 31/08/2026, 2026-08-31.</summary>
    public static DateOnly? Date(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        string[] formats = ["d/M/yy", "d/M/yyyy", "d.M.yy", "d.M.yyyy", "d MMM yy", "d MMM yyyy", "yyyy-MM-dd", "d-M-yyyy"];
        return DateOnly.TryParseExact(s.Trim(), formats, CultureInfo.GetCultureInfo("en-AU"), DateTimeStyles.AllowWhiteSpaces, out var d) ? d : null;
    }

    public static string? Digits(string? s) => s is null ? null : Regex.Replace(s, "[^0-9]", "") is { Length: > 0 } d ? d : null;
}
