using System.Text.Json;
using Ears.Domain.Companies;

namespace Ears.Infrastructure.Configuration;

/// <summary>Companies and known vendor accounts, loaded from companies.json (moves to the database in step 4).</summary>
public sealed class CompanyDirectory
{
    public List<Company> Companies { get; set; } = [];
    public List<VendorAccount> VendorAccounts { get; set; } = [];

    public static CompanyDirectory Load(string path) =>
        JsonSerializer.Deserialize<CompanyDirectory>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
        ?? throw new InvalidDataException($"Cannot read {path}");
}
