using Ears.Application.Abstractions;
using Ears.Application.Companies;
using Ears.Application.Validation;
using Ears.Domain.Companies;
using Ears.Domain.Invoices;
using Ears.Application.Extraction;

namespace Ears.Application.Processing;

public enum ExtractionTier
{
    /// <summary>Tier 1: a tested vendor adapter read the invoice.</summary>
    VendorAdapter,
    /// <summary>Tier 2: no adapter for this vendor; the engine's generic invoice fields were used.</summary>
    Generic,
}

public sealed record ProcessedInvoice(
    StandardInvoice Invoice,
    ExtractionTier Tier,
    string? AdapterKey,
    CompanyMatch Company,
    IReadOnlyList<ValidationIssue> Issues,
    IReadOnlyList<string> ReviewReasons)
{
    /// <summary>Ready invoices can go straight to calculation; everything else waits in the review queue.</summary>
    public bool NeedsReview => ReviewReasons.Count > 0;
}

/// <summary>
/// Turns one engine result into a reviewed-or-ready invoice:
/// pick the vendor adapter (Tier 1) or fall back to the engine's generic fields (Tier 2), then resolve the company,
/// then validate. Tier 2 invoices always go to review (architecture decision AD17).
/// </summary>
public sealed class InvoiceProcessor(IEnumerable<IVendorAdapter> adapters, ICompanyResolver resolver, InvoiceValidator validator)
{
    private readonly IReadOnlyList<IVendorAdapter> _adapters = adapters.ToList();

    public ProcessedInvoice Process(EngineResult result)
    {
        var reasons = new List<string>();
        StandardInvoice invoice;
        ExtractionTier tier;
        string? adapterKey = null;

        var adapter = _adapters.FirstOrDefault(a => a.CanHandle(result));
        if (adapter is not null)
        {
            try
            {
                invoice = adapter.Map(result);
                tier = ExtractionTier.VendorAdapter;
                adapterKey = adapter.AdapterKey;
            }
            catch (Exception ex)
            {
                invoice = Generic(result);
                tier = ExtractionTier.Generic;
                reasons.Add($"Vendor adapter '{adapter.AdapterKey}' failed ({ex.GetType().Name}: {ex.Message}); generic fields used.");
            }
        }
        else
        {
            invoice = Generic(result);
            tier = ExtractionTier.Generic;
            reasons.Add("No vendor adapter for this vendor yet: generic AI extraction, needs a person to check it.");
        }

        var company = resolver.Resolve(invoice, result.Text);
        if (!company.IsResolved) reasons.Add($"Company not decided: {company.Reason}.");

        var checkConfidence = tier == ExtractionTier.Generic && result.ConfidenceCalibrated;
        var issues = validator.Validate(invoice, checkConfidence);
        foreach (var error in issues.Where(i => i.Severity == Severity.Error)) reasons.Add($"{error.Code}: {error.Message}");

        return new ProcessedInvoice(invoice, tier, adapterKey, company, issues, reasons);
    }

    private static StandardInvoice Generic(EngineResult result)
    {
        var invoice = result.Invoice;
        LineRules.Apply(invoice);
        return invoice;
    }
}
