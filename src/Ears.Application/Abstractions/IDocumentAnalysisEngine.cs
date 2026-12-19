using Ears.Domain.Invoices;

namespace Ears.Application.Abstractions;

/// <summary>
/// One extraction engine (Azure Document Intelligence, Azure Content Understanding, local text...).
/// Engines are interchangeable so the POC can compare them on the same invoices.
/// </summary>
public interface IDocumentAnalysisEngine
{
    string Name { get; }
    Task<EngineResult> AnalyzeAsync(byte[] pdf, CancellationToken cancellationToken = default);
}

/// <param name="Invoice">The engine's own invoice fields mapped to the standard model (before any vendor adapter).</param>
/// <param name="Text">Full text / markdown of the document, for adapters and the generic AI extractor.</param>
/// <param name="RawJson">The engine's raw response, kept for audit and re-processing without paying again.</param>
/// <param name="ConfidenceCalibrated">
/// True when the engine's confidence scores can be used as a review threshold (Document Intelligence).
/// Content Understanding's prebuilt analyzer reports low scores on correct values, so it is false there.
/// </param>
public sealed record EngineResult(string Engine, StandardInvoice Invoice, string Text, string? RawJson, TimeSpan Duration, bool ConfidenceCalibrated = true);
