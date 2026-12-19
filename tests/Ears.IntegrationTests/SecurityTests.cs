using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Ears.IntegrationTests;

/// <summary>Step 8: Microsoft Entra ID tokens, security headers and upload rate limiting.</summary>
public class SecurityTests
{
    private const string Tenant = "11111111-1111-1111-1111-111111111111";
    private const string ClientId = "22222222-2222-2222-2222-222222222222";
    private static readonly string Issuer = $"https://login.microsoftonline.com/{Tenant}/v2.0";
    private static readonly SymmetricSecurityKey Key = new(new byte[32].Select((_, i) => (byte)(i * 7 + 3)).ToArray()) { KeyId = "test" };

    /// <summary>The API in Entra ID mode, trusting a local test signing key instead of Microsoft's (no network).</summary>
    private static EarsApiFactory EntraFactory()
    {
        var factory = new EarsApiFactory
        {
            ExtraServices = services => services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, o =>
            {
                o.Configuration = new OpenIdConnectConfiguration { Issuer = Issuer };
                o.ConfigurationManager = null;
                o.TokenValidationParameters.IssuerSigningKey = Key;
            }),
        };
        factory.Settings["Auth:Mode"] = "EntraId";
        factory.Settings["Auth:TenantId"] = Tenant;
        factory.Settings["Auth:ClientId"] = ClientId;
        return factory;
    }

    private static string Token(string[] roles, string? audience = null, DateTime? expires = null, string issuer = "", SecurityKey? key = null) =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer == "" ? Issuer : issuer,
            Audience = audience ?? $"api://{ClientId}",
            Expires = expires ?? DateTime.UtcNow.AddMinutes(30),
            NotBefore = (expires ?? DateTime.UtcNow.AddMinutes(30)).AddHours(-1),
            IssuedAt = (expires ?? DateTime.UtcNow.AddMinutes(30)).AddHours(-1),
            Subject = new ClaimsIdentity([new Claim("preferred_username", "anna@northwind.example"), .. roles.Select(r => new Claim("roles", r))]),
            SigningCredentials = new SigningCredentials(key ?? Key, SecurityAlgorithms.HmacSha256),
        });

    private static HttpClient WithToken(EarsApiFactory f, string token)
    {
        var client = f.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    [Fact]
    public async Task Entra_tokens_decide_who_you_are_and_which_company_you_see()
    {
        using var f = EntraFactory();
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.CreateClient().GetAsync("/api/me")).StatusCode);
        // dev headers mean nothing in Entra mode
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.ClientAs("Company.All,Invoice.Review").GetAsync("/api/me")).StatusCode);

        var me = await WithToken(f, Token(["Company.CONTOSO", "Invoice.Review"])).GetFromJsonAsync<JsonElement>("/api/me");
        Assert.Equal("anna@northwind.example", me.GetProperty("user").GetString());
        Assert.False(me.GetProperty("allCompanies").GetBoolean());
        Assert.Equal("CONTOSO", me.GetProperty("companies")[0].GetString());
        Assert.True(me.GetProperty("canReview").GetBoolean());
        Assert.False(me.GetProperty("canApproveReports").GetBoolean());

        var noRole = WithToken(f, Token(["Company.CONTOSO"]));
        Assert.Equal(HttpStatusCode.Forbidden, (await noRole.GetAsync("/api/review-queue")).StatusCode);
    }

    [Theory]
    [InlineData("wrong-audience")]
    [InlineData("expired")]
    [InlineData("wrong-issuer")]
    [InlineData("wrong-key")]
    public async Task Bad_tokens_are_refused(string what)
    {
        using var f = EntraFactory();
        var token = what switch
        {
            "wrong-audience" => Token(["Company.All"], audience: "api://someone-else"),
            "expired" => Token(["Company.All"], expires: DateTime.UtcNow.AddMinutes(-10)),
            "wrong-issuer" => Token(["Company.All"], issuer: "https://login.microsoftonline.com/another-tenant/v2.0"),
            _ => Token(["Company.All"], key: new SymmetricSecurityKey(new byte[32]) { KeyId = "test" }),
        };
        Assert.Equal(HttpStatusCode.Unauthorized, (await WithToken(f, token).GetAsync("/api/me")).StatusCode);
    }

    [Fact]
    public async Task The_screens_get_public_sign_in_settings_only()
    {
        using var f = EntraFactory();
        var config = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/auth-config");
        Assert.Equal("EntraId", config.GetProperty("mode").GetString());
        Assert.Equal(ClientId, config.GetProperty("clientId").GetString());
        Assert.Equal($"https://login.microsoftonline.com/{Tenant}", config.GetProperty("authority").GetString());
        Assert.Equal($"api://{ClientId}/access_as_user", config.GetProperty("scopes")[0].GetString());

        using var dev = new EarsApiFactory();
        Assert.Equal("Development", (await dev.CreateClient().GetFromJsonAsync<JsonElement>("/api/auth-config")).GetProperty("mode").GetString());
    }

    [Fact]
    public async Task Responses_carry_security_headers_and_api_answers_are_not_cached()
    {
        using var f = new EarsApiFactory();
        var response = await f.ClientAs().GetAsync("/api/me");
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Contains("frame-ancestors 'self'", response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Contains("object-src 'none'", response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal(HttpStatusCode.OK, (await f.CreateClient().GetAsync("/health/ready")).StatusCode);
    }

    [Fact]
    public async Task Uploads_are_rate_limited_per_user()
    {
        using var f = new EarsApiFactory();
        var anna = f.ClientAs(user: "anna@local");
        var codes = new List<HttpStatusCode>();
        for (var i = 0; i < 21; i++)
            codes.Add((await anna.PostAsync("/api/documents", new MultipartFormDataContent())).StatusCode);
        Assert.All(codes.Take(20), c => Assert.Equal(HttpStatusCode.BadRequest, c)); // empty upload, but counted
        Assert.Equal(HttpStatusCode.TooManyRequests, codes[20]);
        // another user is not affected
        Assert.Equal(HttpStatusCode.BadRequest, (await f.ClientAs(user: "ben@local").PostAsync("/api/documents", new MultipartFormDataContent())).StatusCode);
    }

    [Fact]
    public void Development_sign_in_is_refused_outside_development()
    {
        var f = new EarsApiFactory();
        f.Settings["Auth:Mode"] = "Development";
        using var production = f.WithWebHostBuilder(b => b.UseEnvironment("Production"));
        var ex = Assert.ThrowsAny<Exception>(() => production.CreateClient());
        Assert.Contains("only allowed in the Development environment", ex.ToString());
    }
}
