using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Ears.Api.Security;

/// <summary>
/// Local development only (refused outside the Development environment). Everyone is signed in as a developer
/// with all roles. To try a restricted user, send headers: X-Dev-User, X-Dev-Roles (comma-separated app roles).
/// </summary>
public sealed class DevelopmentAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Development";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var user = Request.Headers["X-Dev-User"].FirstOrDefault() ?? "developer@local";
        var roles = Request.Headers["X-Dev-Roles"].FirstOrDefault()?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                    ?? [EarsRoles.AllCompanies, EarsRoles.Upload, EarsRoles.Review, EarsRoles.ApproveReport];
        var claims = new List<Claim> { new(ClaimTypes.Name, user), new("preferred_username", user) };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
    }
}
