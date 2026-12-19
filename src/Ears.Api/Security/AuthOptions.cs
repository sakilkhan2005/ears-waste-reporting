namespace Ears.Api.Security;

/// <summary>Sign-in settings ("Auth" section). The screens read the public part from GET /api/auth-config.</summary>
public sealed class AuthOptions
{
    /// <summary>"EntraId" (default, production) or "Development" (header sign-in, refused outside Development).</summary>
    public string Mode { get; set; } = "EntraId";
    public string Instance { get; set; } = "https://login.microsoftonline.com/";
    public string? TenantId { get; set; }
    /// <summary>Application (client) ID of the EARS app registration.</summary>
    public string? ClientId { get; set; }
    /// <summary>The delegated scope the screens ask for; tokens are issued for this API.</summary>
    public string ScopeName { get; set; } = "access_as_user";

    public bool IsDevelopment => Mode.Equals("Development", StringComparison.OrdinalIgnoreCase);
    public string Authority => $"{Instance.TrimEnd('/')}/{TenantId}/v2.0";
    public string Scope => $"api://{ClientId}/{ScopeName}";
}
