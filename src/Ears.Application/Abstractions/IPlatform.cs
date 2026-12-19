namespace Ears.Application.Abstractions;

/// <summary>Stores original invoice files. Local folder in development, Azure Blob Storage in Azure.</summary>
public interface IDocumentStore
{
    Task SaveAsync(string path, byte[] content, CancellationToken cancellationToken = default);
    Task<byte[]> ReadAsync(string path, CancellationToken cancellationToken = default);
}

/// <summary>
/// Which companies the current caller may see. "All" is for central reviewers, administrators and the background
/// worker; it is also the only access that sees invoices whose company is not decided yet.
/// </summary>
public interface ICompanyAccess
{
    string UserName { get; }
    bool AllCompanies { get; }
    IReadOnlyCollection<string> Companies { get; }
}

public sealed record FixedCompanyAccess(string UserName, bool AllCompanies, IReadOnlyCollection<string> Companies) : ICompanyAccess
{
    public static FixedCompanyAccess System { get; } = new("system", true, []);
    public bool CanAccess(string? companyCode) => AllCompanies || (companyCode is not null && Companies.Contains(companyCode));
}
