using Azure.Identity;
using Azure.Storage.Blobs;
using Ears.Application.Abstractions;

namespace Ears.Infrastructure.Storage;

public sealed class StorageOptions
{
    /// <summary>"Local" (a folder, for development) or "Blob" (Azure Blob Storage).</summary>
    public string Provider { get; set; } = "Local";
    public string LocalFolder { get; set; } = "data/documents";
    /// <summary>e.g. https://earsdocs.blob.core.windows.net – signs in with Managed Identity / Entra ID, no keys.</summary>
    public string? BlobServiceUri { get; set; }
    /// <summary>Alternative to BlobServiceUri for local emulators (Azurite). Never commit a real one.</summary>
    public string? BlobConnectionString { get; set; }
    public string Container { get; set; } = "invoices";
}

public sealed class LocalDocumentStore(string root) : IDocumentStore
{
    public async Task SaveAsync(string path, byte[] content, CancellationToken cancellationToken = default)
    {
        var full = Full(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        if (!File.Exists(full)) await File.WriteAllBytesAsync(full, content, cancellationToken); // originals are never overwritten
    }

    public Task<byte[]> ReadAsync(string path, CancellationToken cancellationToken = default) => File.ReadAllBytesAsync(Full(path), cancellationToken);

    private string Full(string path)
    {
        var full = Path.GetFullPath(Path.Combine(root, path));
        if (!full.StartsWith(Path.GetFullPath(root), StringComparison.Ordinal)) throw new ArgumentException("Invalid path", nameof(path));
        return full;
    }
}

public sealed class BlobDocumentStore : IDocumentStore
{
    private readonly BlobContainerClient _container;

    public BlobDocumentStore(StorageOptions options)
    {
        var service = !string.IsNullOrWhiteSpace(options.BlobConnectionString)
            ? new BlobServiceClient(options.BlobConnectionString)
            : new BlobServiceClient(new Uri(options.BlobServiceUri ?? throw new ArgumentException("Storage:BlobServiceUri is required")), new DefaultAzureCredential());
        _container = service.GetBlobContainerClient(options.Container);
    }

    public async Task SaveAsync(string path, byte[] content, CancellationToken cancellationToken = default)
    {
        await _container.CreateIfNotExistsAsync(cancellationToken: cancellationToken);
        var blob = _container.GetBlobClient(path);
        if (!await blob.ExistsAsync(cancellationToken))
            await blob.UploadAsync(BinaryData.FromBytes(content), overwrite: false, cancellationToken);
    }

    public async Task<byte[]> ReadAsync(string path, CancellationToken cancellationToken = default) =>
        (await _container.GetBlobClient(path).DownloadContentAsync(cancellationToken)).Value.Content.ToArray();
}
