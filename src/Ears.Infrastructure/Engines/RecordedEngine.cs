using System.Security.Cryptography;
using Ears.Application.Abstractions;
using Ears.Domain.Invoices;

namespace Ears.Infrastructure.Engines;

/// <summary>
/// Replays markdown that a real engine returned earlier (saved as &lt;file&gt;.pdf.md or .pdf.txt), so vendor adapters
/// can be developed and tested offline without calling Azure or paying for pages again.
/// Only the text is replayed; the engine's generic fields are empty, so this is for Tier 1 adapters.
/// </summary>
/// <param name="pdfFolder">Optional folder with the original PDFs: lets <see cref="AnalyzeAsync"/> recognise a PDF by its content.</param>
public sealed class RecordedEngine(string folder, string label = "Recorded", string? pdfFolder = null) : IDocumentAnalysisEngine
{
    private readonly Lazy<Dictionary<string, string>> _byHash = new(() =>
        pdfFolder is not null && Directory.Exists(pdfFolder)
            ? Directory.GetFiles(pdfFolder, "*.pdf").ToDictionary(f => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))), f => Path.GetFileName(f))
            : []);

    public string Name => $"{label}:{Path.GetFileName(Path.TrimEndingDirectorySeparator(folder))}";

    /// <summary>Finds the recorded output for a PDF by its SHA-256 (needs pdfFolder). Unknown PDFs fail like an engine error.</summary>
    public Task<EngineResult> AnalyzeAsync(byte[] pdf, CancellationToken cancellationToken = default)
    {
        var hash = Convert.ToHexString(SHA256.HashData(pdf));
        if (!_byHash.Value.TryGetValue(hash, out var name) || !Has(name))
            throw new InvalidOperationException("No recorded engine output for this PDF (replay only knows the test invoices).");
        return Task.FromResult(Load(name));
    }

    public bool Has(string pdfFileName) => Find(pdfFileName) is not null;

    public EngineResult Load(string pdfFileName)
    {
        var path = Find(pdfFileName) ?? throw new FileNotFoundException($"No recorded output for {pdfFileName} in {folder}");
        return new EngineResult(Name, new StandardInvoice(), File.ReadAllText(path), null, TimeSpan.Zero, ConfidenceCalibrated: false);
    }

    private string? Find(string pdfFileName) =>
        new[] { ".md", ".txt" }.Select(ext => Path.Combine(folder, pdfFileName + ext)).FirstOrDefault(File.Exists);
}
