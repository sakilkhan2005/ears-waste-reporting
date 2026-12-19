using Ears.Domain.Invoices;

namespace Ears.Application.Abstractions;

/// <summary>
/// Tier 1: deterministic, unit-tested mapping for a known vendor layout (built in step 3).
/// Takes the engine output and returns a corrected, complete standard invoice.
/// </summary>
public interface IVendorAdapter
{
    string AdapterKey { get; }
    bool CanHandle(EngineResult result);
    StandardInvoice Map(EngineResult result);
}

/// <summary>Tier 2: generic AI extraction for vendors without an adapter. Output always goes to human review.</summary>
public interface IGenericInvoiceExtractor
{
    Task<StandardInvoice> ExtractAsync(EngineResult result, CancellationToken cancellationToken = default);
}
