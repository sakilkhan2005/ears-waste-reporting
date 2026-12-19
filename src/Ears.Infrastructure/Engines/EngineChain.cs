using Ears.Application.Abstractions;

namespace Ears.Infrastructure.Engines;

public sealed class ExtractionOptions
{
    /// <summary>
    /// Engines in order of preference. "cu" = Content Understanding (main), "di" = Document Intelligence (fallback),
    /// "replay" = saved output for the test invoices (local development without Azure).
    /// Empty means ["cu", "di"]. (No default items here: the configuration binder would append to them.)
    /// </summary>
    public List<string> Engines { get; set; } = [];
    public string ReplayFolder { get; set; } = "samples/engine-output/content-understanding";
    public string ReplayInvoicesFolder { get; set; } = "samples/invoices";
}

/// <summary>Tries each configured engine in turn; the first one that answers wins. All failing fails the job (it is retried).</summary>
public sealed class EngineChain(IReadOnlyList<IDocumentAnalysisEngine> engines)
{
    public IReadOnlyList<IDocumentAnalysisEngine> Engines => engines;

    public async Task<EngineResult> AnalyzeAsync(byte[] pdf, CancellationToken cancellationToken)
    {
        if (engines.Count == 0) throw new InvalidOperationException("No extraction engine is configured (Extraction:Engines).");
        var errors = new List<string>();
        foreach (var engine in engines)
        {
            try { return await engine.AnalyzeAsync(pdf, cancellationToken); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                errors.Add($"{engine.Name}: {ex.Message}");
            }
        }
        throw new InvalidOperationException("All extraction engines failed. " + string.Join(" | ", errors));
    }
}
