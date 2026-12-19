using System.Text.RegularExpressions;
using Ears.Domain.Companies;
using Ears.Domain.Invoices;

namespace Ears.Application.Companies;

public interface ICompanyResolver
{
    /// <param name="documentText">Full document text. When given, a name-only match is cross-checked against it.</param>
    CompanyMatch Resolve(StandardInvoice invoice, string? documentText = null);
}

/// <summary>
/// Decides which group company an invoice belongs to, strongest evidence first:
/// 1. vendor account number, 2. bill-to ABN, 3. bill-to name aliases.
/// If more than one company matches, or none does, the invoice is not guessed: it goes to exceptions.
/// A name match is the weakest evidence, so it is cross-checked against the whole document: if another group
/// company's name also appears (Riverbend Waste bills "CONTOSO HEALTH PTY LTD / NORTHWIND"), the result is Ambiguous.
/// </summary>
public sealed class CompanyResolver(IReadOnlyList<Company> companies, IReadOnlyList<VendorAccount> accounts) : ICompanyResolver
{
    public CompanyMatch Resolve(StandardInvoice invoice, string? documentText = null)
    {
        if (!string.IsNullOrWhiteSpace(invoice.VendorAccountNumber))
        {
            var account = accounts.FirstOrDefault(a =>
                Normalise(a.AccountNumber) == Normalise(invoice.VendorAccountNumber) &&
                VendorMatches(a.VendorName, invoice.VendorName));
            if (account is not null)
                return new(account.CompanyCode, CompanyMatchMethod.VendorAccount, $"Vendor account {account.AccountNumber}");
        }

        if (!string.IsNullOrWhiteSpace(invoice.BillToAbn))
        {
            var byAbn = companies.FirstOrDefault(c => c.Abn is not null && Digits(c.Abn) == Digits(invoice.BillToAbn));
            if (byAbn is not null)
                return new(byAbn.Code, CompanyMatchMethod.Abn, $"Bill-to ABN {invoice.BillToAbn}");
        }

        var name = invoice.BillToName ?? string.Empty;
        var matched = companies.Where(c => c.Aliases.Any(alias => ContainsWord(name, alias))).Select(c => c.Code).Distinct().ToList();
        if (matched.Count == 1 && !string.IsNullOrWhiteSpace(documentText))
        {
            var others = companies.Where(c => c.Code != matched[0] && c.Aliases.Any(alias => ContainsWord(documentText, alias))).Select(c => c.Code).ToList();
            if (others.Count > 0)
                return new(null, CompanyMatchMethod.Ambiguous,
                    $"Bill-to \"{name}\" matches {matched[0]}, but the document also names {string.Join(" and ", others)}");
        }

        return matched.Count switch
        {
            1 => new(matched[0], CompanyMatchMethod.NameAlias, $"Bill-to name \"{name}\""),
            0 => new(null, CompanyMatchMethod.None, $"No company recognised in bill-to \"{name}\""),
            _ => new(null, CompanyMatchMethod.Ambiguous, $"Bill-to \"{name}\" matches {string.Join(" and ", matched)}"),
        };
    }

    private static bool VendorMatches(string configured, string? onInvoice) =>
        onInvoice is null || Normalise(onInvoice).Contains(Normalise(configured)) || Normalise(configured).Contains(Normalise(onInvoice));

    private static bool ContainsWord(string text, string alias) =>
        Regex.IsMatch(text, $@"(?<![A-Za-z0-9]){Regex.Escape(alias)}(?![A-Za-z0-9])", RegexOptions.IgnoreCase);

    private static string Normalise(string s) => Regex.Replace(s, "[^A-Za-z0-9]", "").ToUpperInvariant();
    private static string Digits(string s) => Regex.Replace(s, "[^0-9]", "");
}
