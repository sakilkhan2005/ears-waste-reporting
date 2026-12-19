using System.Net;
using System.Text.RegularExpressions;

namespace Ears.Application.Text;

/// <summary>One table row. Cells keep line breaks (from &lt;br&gt;) as '\n'.</summary>
public sealed record MdRow(IReadOnlyList<string> Cells, bool IsHeader)
{
    public string this[int index] => index >= 0 && index < Cells.Count ? Cells[index] : string.Empty;
    public bool IsEmpty => Cells.All(string.IsNullOrWhiteSpace);
    public string Joined => string.Join(" | ", Cells.Where(c => c.Length > 0));
}

/// <summary>A table from the document, with the page it starts on (1-based).</summary>
public sealed record MdTable(int Page, IReadOnlyList<MdRow> Rows)
{
    public MdRow? Header => Rows.FirstOrDefault(r => r.IsHeader);
    public IEnumerable<MdRow> Body => Rows.Where(r => !r.IsHeader);

    /// <summary>Index of the first header cell containing <paramref name="name"/> (case-insensitive), or -1.</summary>
    public int Column(string name) =>
        Header is { } h ? h.Cells.ToList().FindIndex(c => c.Contains(name, StringComparison.OrdinalIgnoreCase)) : -1;
}

/// <summary>
/// Reads the markdown that Azure Content Understanding (and Document Intelligence with markdown output) returns:
/// plain text lines plus HTML tables. Vendor adapters use it to read invoices deterministically, so the result
/// does not depend on how the AI model chose to fill its generic invoice fields.
/// </summary>
public sealed partial class MarkdownDocument
{
    public string Markdown { get; }
    public IReadOnlyList<MdTable> Tables { get; }

    /// <summary>Non-empty text lines outside tables, without markdown markers or HTML comments.</summary>
    public IReadOnlyList<string> Lines { get; }

    /// <summary>All text, tables included, as plain text (for searching).</summary>
    public string PlainText { get; }

    private MarkdownDocument(string markdown)
    {
        Markdown = markdown;
        var tables = new List<MdTable>();
        foreach (Match m in TableRegex().Matches(markdown))
        {
            var page = 1 + PageBreakRegex().Matches(markdown[..m.Index]).Count;
            tables.Add(new MdTable(page, ParseRows(m.Groups[1].Value)));
        }
        Tables = tables;

        var outside = TableRegex().Replace(markdown, "\n");
        outside = CommentRegex().Replace(outside, "\n");
        Lines = outside.Split('\n')
            .Select(l => Clean(Regex.Replace(l, @"^\s*#+\s*", "")))
            .Where(l => l.Length > 0 && !l.StartsWith("![", StringComparison.Ordinal))
            .ToList();

        PlainText = Clean(WebUtility.HtmlDecode(Regex.Replace(CommentRegex().Replace(markdown, " "), "<[^>]+>", " ")));
    }

    public static MarkdownDocument Parse(string? markdown) => new(markdown ?? string.Empty);

    public int PageCount => 1 + PageBreakRegex().Matches(Markdown).Count;

    /// <summary>Tables whose header row contains every one of the given column names.</summary>
    public IEnumerable<MdTable> TablesWithColumns(params string[] columns) =>
        Tables.Where(t => t.Header is not null && columns.All(c => t.Column(c) >= 0));

    /// <summary>
    /// Finds a labelled value anywhere in the document:
    /// a table row "label | value", a cell "label value", a line "label: value", or a line "label" followed by the value line.
    /// Multi-line cells (label1&lt;br&gt;label2 | value1&lt;br&gt;value2) are paired line by line. Header rows are ignored.
    /// </summary>
    public string? Value(params string[] labels) => Candidates(labels).FirstOrDefault();

    /// <summary>First labelled value that parses as an amount.</summary>
    public decimal? Money(params string[] labels) =>
        Candidates(labels).Select(v => Ears.Application.Text.Parse.Amount(v)).FirstOrDefault(v => v is not null);

    /// <summary>First labelled value that parses as a day-first date.</summary>
    public DateOnly? Date(params string[] labels) =>
        Candidates(labels).Select(v => Ears.Application.Text.Parse.Date(v)).FirstOrDefault(v => v is not null);

    public IEnumerable<string> Candidates(params string[] labels)
    {
        foreach (var label in labels)
        {
            var pattern = new Regex($@"^\s*{Regex.Escape(label).Replace(@"\ ", @"\s*")}(?:\s*[:#.])*\s*", RegexOptions.IgnoreCase);

            foreach (var row in Tables.SelectMany(t => t.Body))
            {
                for (var i = 0; i < row.Cells.Count; i++)
                {
                    var parts = row.Cells[i].Split('\n');
                    for (var p = 0; p < parts.Length; p++)
                    {
                        var m = pattern.Match(parts[p]);
                        if (!m.Success) continue;
                        var rest = parts[p][m.Length..].Trim();
                        if (rest.Length > 0) { yield return rest; continue; }
                        // value in a later cell of the same row (skip empty and currency-code cells)
                        for (var j = i + 1; j < row.Cells.Count; j++)
                        {
                            var valueParts = row.Cells[j].Split('\n');
                            var v = (valueParts.Length == parts.Length ? valueParts[p] : row.Cells[j]).Trim();
                            if (v.Length > 0 && v is not ("AUD" or "$")) { yield return v; break; }
                        }
                    }
                }
            }

            for (var i = 0; i < Lines.Count; i++)
            {
                var m = pattern.Match(Lines[i]);
                if (!m.Success) continue;
                var rest = Lines[i][m.Length..].Trim();
                if (rest.Length > 0) yield return rest;
                else if (i + 1 < Lines.Count) yield return Lines[i + 1];
            }
        }
    }

    /// <summary>The text lines that follow a line matching <paramref name="label"/>, up to <paramref name="max"/>.</summary>
    public IReadOnlyList<string> LinesAfter(string label, int max)
    {
        var i = Lines.ToList().FindIndex(l => l.StartsWith(label, StringComparison.OrdinalIgnoreCase));
        if (i < 0) return [];
        var first = Lines[i][label.Length..].Trim(' ', ':');
        var result = new List<string>();
        if (first.Length > 0) result.Add(first);
        result.AddRange(Lines.Skip(i + 1).Take(max - result.Count));
        return result;
    }

    private static List<MdRow> ParseRows(string tableHtml)
    {
        var rows = new List<MdRow>();
        foreach (Match row in RowRegex().Matches(tableHtml))
        {
            var cells = new List<string>();
            var isHeader = false;
            foreach (Match cell in CellRegex().Matches(row.Groups[1].Value))
            {
                isHeader |= cell.Groups[1].Value.Equals("th", StringComparison.OrdinalIgnoreCase);
                var text = Regex.Replace(cell.Groups[3].Value, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
                text = WebUtility.HtmlDecode(Regex.Replace(text, "<[^>]+>", ""));
                text = string.Join('\n', text.Split('\n').Select(Clean));
                cells.Add(text.Trim('\n'));
                var span = ColspanRegex().Match(cell.Groups[2].Value);
                if (span.Success)
                    for (var extra = int.Parse(span.Groups[1].Value) - 1; extra > 0; extra--) cells.Add(string.Empty);
            }
            rows.Add(new MdRow(cells, isHeader));
        }
        return rows;
    }

    private static string Clean(string s) => Regex.Replace(s, @"[ \t ]+", " ").Trim();

    [GeneratedRegex(@"<table[^>]*>(.*?)</table>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex TableRegex();

    [GeneratedRegex(@"<tr[^>]*>(.*?)</tr>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex RowRegex();

    [GeneratedRegex(@"<(td|th)([^>]*)>(.*?)</\1>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex CellRegex();

    [GeneratedRegex(@"colspan\s*=\s*""?(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex ColspanRegex();

    [GeneratedRegex(@"<!--\s*PageBreak\s*-->", RegexOptions.IgnoreCase)]
    private static partial Regex PageBreakRegex();

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex CommentRegex();
}
