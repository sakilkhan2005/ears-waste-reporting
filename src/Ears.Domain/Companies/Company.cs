namespace Ears.Domain.Companies;

/// <summary>A group company whose vendor invoices EARS processes (NORTHWIND, CONTOSO, FABRIKAM).</summary>
public sealed class Company
{
    public required string Code { get; init; }
    public required string LegalName { get; init; }
    public string? Abn { get; init; }
    /// <summary>Names that may appear in the invoice bill-to block, e.g. "CONTOSO", "CONTOSO HEALTH", "CONTOSO".</summary>
    public List<string> Aliases { get; init; } = [];
}

/// <summary>A vendor's customer account that is known to belong to one company.</summary>
public sealed class VendorAccount
{
    public required string VendorName { get; init; }
    public required string AccountNumber { get; init; }
    public required string CompanyCode { get; init; }
}

public enum CompanyMatchMethod { None, VendorAccount, Abn, NameAlias, Ambiguous }

public sealed record CompanyMatch(string? CompanyCode, CompanyMatchMethod Method, string Reason)
{
    public bool IsResolved => CompanyCode is not null;
}
