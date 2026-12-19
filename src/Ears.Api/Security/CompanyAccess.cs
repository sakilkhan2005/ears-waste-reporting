using System.Security.Claims;
using Ears.Application.Abstractions;

namespace Ears.Api.Security;

/// <summary>
/// The company access for the current request or worker run. Starts with no access at all; the middleware fills
/// it from the signed-in user's roles, and the worker switches it to system access.
/// </summary>
public sealed class ScopedCompanyAccess : ICompanyAccess
{
    private ICompanyAccess _current = new FixedCompanyAccess("anonymous", false, []);
    public string UserName => _current.UserName;
    public bool AllCompanies => _current.AllCompanies;
    public IReadOnlyCollection<string> Companies => _current.Companies;
    public void Set(ICompanyAccess access) => _current = access;
    public bool CanAccess(string? companyCode) => AllCompanies || (companyCode is not null && Companies.Contains(companyCode));
}

/// <summary>
/// App roles defined on the EARS app registration in Entra ID:
/// Company.All, Company.NORTHWIND, Company.CONTOSO, Company.FABRIKAM – which companies' invoices a user can see;
/// Invoice.Upload, Invoice.Review, Report.Approve – what they can do.
/// </summary>
public static class EarsRoles
{
    public const string CompanyPrefix = "Company.";
    public const string AllCompanies = "Company.All";
    public const string Upload = "Invoice.Upload";
    public const string Review = "Invoice.Review";
    /// <summary>Business approver: closes and reopens reporting months.</summary>
    public const string ApproveReport = "Report.Approve";

    public static FixedCompanyAccess FromUser(ClaimsPrincipal user)
    {
        var roles = user.FindAll(ClaimTypes.Role).Concat(user.FindAll("roles")).Select(c => c.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var name = user.FindFirst("preferred_username")?.Value ?? user.FindFirst(ClaimTypes.Email)?.Value ?? user.Identity?.Name ?? "unknown";
        var companies = roles.Where(r => r.StartsWith(CompanyPrefix, StringComparison.OrdinalIgnoreCase) && !r.Equals(AllCompanies, StringComparison.OrdinalIgnoreCase))
            .Select(r => r[CompanyPrefix.Length..].ToUpperInvariant()).ToList();
        return new FixedCompanyAccess(name, roles.Contains(AllCompanies), companies);
    }
}
