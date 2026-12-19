namespace Ears.Infrastructure.Configuration;

public sealed class DocumentIntelligenceOptions
{
    public string? Endpoint { get; set; }
    public string? Key { get; set; }                 // leave empty to use DefaultAzureCredential (Entra ID)
    public string ModelId { get; set; } = "prebuilt-invoice";
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Endpoint);
}

public sealed class ContentUnderstandingOptions
{
    public string? Endpoint { get; set; }            // Microsoft Foundry resource, e.g. https://xxx.services.ai.azure.com/
    public string? Key { get; set; }
    public string AnalyzerId { get; set; } = "prebuilt-invoice";
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Endpoint);
}
