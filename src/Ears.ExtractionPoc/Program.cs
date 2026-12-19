using System.Text;
using Ears.Application.Abstractions;
using Ears.Application.Adapters;
using Ears.Application.Processing;
using Ears.Application.Companies;
using Ears.Application.Evaluation;
using Ears.Application.Validation;
using Ears.Infrastructure.Configuration;
using Ears.Infrastructure.Engines;
using Microsoft.Extensions.Configuration;

// EARS extraction POC: runs every test invoice through each configured engine, then through the vendor adapters
// (step 3), and scores both against the ground truth.
// Usage: dotnet run --project src/Ears.ExtractionPoc -- [--engines local,di,cu,replay] [--replay dir] [--input dir] [--truth dir] [--out dir]
//   replay = re-use markdown saved from an earlier Content Understanding run (no Azure call, no cost).
var arguments = ParseArgs(args);
var root = FindRepoRoot();
var input = arguments.GetValueOrDefault("input", Path.Combine(root, "samples", "invoices"));
var truthDir = arguments.GetValueOrDefault("truth", Path.Combine(root, "samples", "ground-truth"));
var outDir = arguments.GetValueOrDefault("out", Path.Combine(root, "poc-results"));
var replayDir = arguments.GetValueOrDefault("replay", Path.Combine(root, "samples", "engine-output", "content-understanding"));
var wanted = arguments.GetValueOrDefault("engines", "local,di,cu").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

var config = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: true)
    .AddJsonFile("appsettings.Development.json", optional: true)
    .AddEnvironmentVariables("EARS_")
    .Build();

var di = config.GetSection("DocumentIntelligence").Get<DocumentIntelligenceOptions>() ?? new();
var cu = config.GetSection("ContentUnderstanding").Get<ContentUnderstandingOptions>() ?? new();

var engines = new List<IDocumentAnalysisEngine>();
foreach (var name in wanted)
{
    switch (name.ToLowerInvariant())
    {
        case "local": engines.Add(new LocalPdfTextEngine()); break;
        case "di" when di.IsConfigured: engines.Add(new DocumentIntelligenceEngine(di)); break;
        case "cu" when cu.IsConfigured: engines.Add(new ContentUnderstandingEngine(cu)); break;
        case "replay": engines.Add(new RecordedEngine(replayDir, "Replay")); break;
        case "di" or "cu": Console.WriteLine($"Skipping '{name}': endpoint not configured (see README)."); break;
        default: Console.WriteLine($"Unknown engine '{name}'. Use local, di, cu or replay."); break;
    }
}

var directory = CompanyDirectory.Load(Path.Combine(root, "config", "companies.json"));
var resolver = new CompanyResolver(directory.Companies, directory.VendorAccounts);
var validator = new InvoiceValidator();
var processor = new InvoiceProcessor(VendorAdapters.All(), resolver, validator);
var truths = GroundTruth.LoadFolder(truthDir).ToDictionary(t => t.File, StringComparer.OrdinalIgnoreCase);
Directory.CreateDirectory(outDir);

var report = new StringBuilder();
report.AppendLine($"# EARS extraction POC – {DateTime.Now:yyyy-MM-dd HH:mm}");
report.AppendLine();
report.AppendLine("| Invoice | Engine | Stage | Header fields | Lines found / expected | Quantities | Company | Errors | Status | Seconds |");
report.AppendLine("|---|---|---|---|---|---|---|---|---|---|");
var details = new StringBuilder();

foreach (var file in Directory.GetFiles(input, "*.pdf").OrderBy(f => f))
{
    var name = Path.GetFileName(file);
    var bytes = await File.ReadAllBytesAsync(file);
    truths.TryGetValue(name, out var truth);

    foreach (var engine in engines)
    {
        Console.Write($"{name} -> {engine.Name} ... ");
        EngineResult result;
        try
        {
            if (engine is RecordedEngine recorded)
            {
                if (!recorded.Has(name)) { Console.WriteLine("no recorded output, skipped"); continue; }
                result = recorded.Load(name);
            }
            else result = await engine.AnalyzeAsync(bytes);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"FAILED: {ex.Message}");
            report.AppendLine($"| {name} | {engine.Name} | | failed: {ex.Message.Replace('|', '/').ReplaceLineEndings(" ")} | | | | | | |");
            continue;
        }

        var engineDir = Path.Combine(outDir, Safe(engine.Name));
        Directory.CreateDirectory(engineDir);
        if (engine is not RecordedEngine) await File.WriteAllTextAsync(Path.Combine(engineDir, name + ".txt"), result.Text);
        if (engine is not RecordedEngine && result.RawJson is not null) await File.WriteAllTextAsync(Path.Combine(engineDir, name + ".json"), result.RawJson);

        if (engine is LocalPdfTextEngine)
        {
            var hasText = result.Text.Length > 200;
            var numberFound = truth?.Invoice.InvoiceNumber is { } no && result.Text.Contains(no, StringComparison.OrdinalIgnoreCase);
            Console.WriteLine(hasText ? $"text layer OK ({result.Text.Length} chars, invoice no. {(numberFound ? "found" : "NOT found")})" : "no text layer (scanned) - needs OCR");
            report.AppendLine($"| {name} | {engine.Name} | text | text layer {(hasText ? "yes" : "no")} | – | – | – | – | – | {result.Duration.TotalSeconds:N1} |");
            continue;
        }

        // Stage 1: the engine's own generic fields (not available when replaying recorded text).
        if (engine is not RecordedEngine)
        {
            var rawIssues = validator.Validate(result.Invoice, result.ConfidenceCalibrated);
            var rawCompany = resolver.Resolve(result.Invoice);
            AddRows(name, engine.Name, "engine fields", result.Invoice, rawCompany, rawIssues, null, truth, result.Duration);
        }

        // Stage 2: vendor adapter (Tier 1) or generic fallback (Tier 2), company check, validation.
        var processed = processor.Process(result with { Invoice = Clone(result.Invoice) });
        var stage = processed.Tier == ExtractionTier.VendorAdapter ? $"adapter: {processed.AdapterKey}" : "generic (no adapter)";
        AddRows(name, engine.Name, stage, processed.Invoice, processed.Company, processed.Issues, processed, truth, result.Duration);

        var errors = processed.Issues.Count(i => i.Severity == Severity.Error);
        Console.WriteLine($"done in {result.Duration.TotalSeconds:N1}s, {stage}, {processed.Invoice.Lines.Count} lines, {errors} errors, {(processed.NeedsReview ? "needs review" : "ready")}");
    }
}

report.AppendLine();
report.AppendLine("Header fields = invoice number, date, vendor, bill-to, subtotal, GST, total. Lines are matched on amount. ");
report.AppendLine("Stage 'engine fields' is the engine's generic invoice output; stage 'adapter' is after the vendor adapter (step 3). ");
report.AppendLine("Status 'ready' means no errors and the company is decided; anything else goes to the review queue.");
report.AppendLine();
report.Append(details);
var reportPath = Path.Combine(outDir, "poc-report.md");
await File.WriteAllTextAsync(reportPath, report.ToString());
Console.WriteLine();
Console.WriteLine($"Report: {reportPath}");
return 0;

void AddRows(string file, string engineName, string stageName, Ears.Domain.Invoices.StandardInvoice invoice, Ears.Domain.Companies.CompanyMatch company,
    IReadOnlyList<ValidationIssue> issues, ProcessedInvoice? processed, GroundTruth? truth, TimeSpan duration)
{
    var errorCount = issues.Count(i => i.Severity == Severity.Error);
    var status = processed is null ? "–" : processed.NeedsReview ? "review" : "ready";
    string companyText = company.CompanyCode ?? company.Method.ToString();
    if (truth?.ExpectedCompany is { } exp)
        companyText += (exp == "AMBIGUOUS" ? !company.IsResolved : exp == company.CompanyCode) ? " ✓" : $" ✗ (expected {exp})";

    if (truth is null)
    {
        report.AppendLine($"| {file} | {engineName} | {stageName} | no ground truth | {invoice.Lines.Count} / ? | – | {companyText} | {errorCount} | {status} | {duration.TotalSeconds:N1} |");
        return;
    }

    var score = ExtractionScorer.Score(truth, invoice, engineName);
    report.AppendLine($"| {file} | {engineName} | {stageName} | {score.HeaderAccuracy:P0} | {score.MatchedLines} / {score.ExpectedLines} ({score.LineRecall:P0}) | {score.QuantityAccuracy:P0} | {companyText} | {errorCount} | {status} | {duration.TotalSeconds:N1} |");
    details.AppendLine($"## {file} – {engineName} – {stageName}");
    details.AppendLine();
    details.AppendLine("| Field | Expected | Extracted | Match |");
    details.AppendLine("|---|---|---|---|");
    foreach (var f in score.HeaderFields) details.AppendLine($"| {f.Field} | {f.Expected} | {f.Actual?.ReplaceLineEndings(" ")} | {(f.Match ? "✓" : "✗")} |");
    details.AppendLine();
    details.AppendLine($"Company: {company.CompanyCode ?? "unresolved"} ({company.Method}: {company.Reason.ReplaceLineEndings(" ")})");
    details.AppendLine();
    if (processed is not null)
        foreach (var reason in processed.ReviewReasons) details.AppendLine($"- Review: {reason}");
    foreach (var issue in issues) details.AppendLine($"- **{issue.Severity}** {issue.Code}: {issue.Message.ReplaceLineEndings(" ")}");
    details.AppendLine();
}

static Ears.Domain.Invoices.StandardInvoice Clone(Ears.Domain.Invoices.StandardInvoice i) =>
    System.Text.Json.JsonSerializer.Deserialize<Ears.Domain.Invoices.StandardInvoice>(System.Text.Json.JsonSerializer.Serialize(i))!;

static Dictionary<string, string> ParseArgs(string[] a)
{
    var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    for (var i = 0; i < a.Length - 1; i++)
        if (a[i].StartsWith("--")) d[a[i][2..]] = a[++i];
    return d;
}

static string FindRepoRoot()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Ears.Extraction.sln")) && !File.Exists(Path.Combine(dir.FullName, "Ears.Extraction.slnx")))
        dir = dir.Parent;
    return dir?.FullName ?? Directory.GetCurrentDirectory();
}

static string Safe(string s) => string.Concat(s.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c == ':' ? '_' : c));
