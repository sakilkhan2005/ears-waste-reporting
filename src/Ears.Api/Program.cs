using System.Security.Claims;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Azure.Monitor.OpenTelemetry.AspNetCore;
using Ears.Api.Endpoints;
using Ears.Api.Security;
using Ears.Api.Worker;
using Ears.Application.Abstractions;
using Ears.Infrastructure;
using Ears.Infrastructure.Jobs;
using Ears.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;

// EARS API: upload invoices, background extraction, review, kg reporting, monthly close; serves the React screens.
// Local:  dotnet run --project src/Ears.Api   (SQLite + local folder + replay engine, no Azure, dev sign-in)
var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddEnvironmentVariables("EARS_");

var root = FindRepoRoot(builder.Environment.ContentRootPath);
builder.Services.AddEarsInfrastructure(builder.Configuration, root);

builder.Services.AddScoped<ScopedCompanyAccess>();
builder.Services.AddScoped<ICompanyAccess>(sp => sp.GetRequiredService<ScopedCompanyAccess>());
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();

// Application Insights (only when a connection string is configured, i.e. in Azure)
if (!string.IsNullOrWhiteSpace(builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]))
    builder.Services.AddOpenTelemetry().UseAzureMonitor();

// App Service terminates TLS in front of the app
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

// ---- sign-in ----
var auth = builder.Configuration.GetSection("Auth").Get<AuthOptions>() ?? new();
builder.Services.AddSingleton(auth);
if (auth.IsDevelopment)
{
    if (!builder.Environment.IsDevelopment())
        throw new InvalidOperationException("Auth:Mode=Development is only allowed in the Development environment.");
    builder.Services.AddAuthentication(DevelopmentAuthHandler.SchemeName)
        .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, DevelopmentAuthHandler>(DevelopmentAuthHandler.SchemeName, null);
}
else
{
    if (string.IsNullOrWhiteSpace(auth.TenantId) || string.IsNullOrWhiteSpace(auth.ClientId))
        throw new InvalidOperationException("Auth:TenantId and Auth:ClientId (the EARS app registration) are required when Auth:Mode is EntraId.");
    // Entra ID: one app registration "EARS" is both the single-page app and the API it calls; it defines the app roles.
    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
    {
        o.Authority = auth.Authority;
        o.TokenValidationParameters.ValidAudiences = [auth.ClientId, $"api://{auth.ClientId}"];
        o.TokenValidationParameters.ValidIssuers = [$"https://login.microsoftonline.com/{auth.TenantId}/v2.0", $"https://sts.windows.net/{auth.TenantId}/"];
        o.TokenValidationParameters.RoleClaimType = "roles";
        o.TokenValidationParameters.NameClaimType = "preferred_username";
        o.MapInboundClaims = false;
    });
}
builder.Services.AddAuthorizationBuilder()
    .AddPolicy("Upload", p => p.RequireRole(EarsRoles.Upload, EarsRoles.Review))
    .AddPolicy("Review", p => p.RequireRole(EarsRoles.Review))
    .AddPolicy("ApproveReport", p => p.RequireRole(EarsRoles.ApproveReport));

// Uploads are expensive (Azure extraction): limit each user to 20 upload requests a minute.
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("upload", context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirstValue("preferred_username") ?? context.User.Identity?.Name ?? context.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

var jobOptions = builder.Configuration.GetSection("Jobs").Get<JobOptions>() ?? new();
if (jobOptions.RunWorker) builder.Services.AddHostedService<JobWorker>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<ScopedCompanyAccess>().Set(FixedCompanyAccess.System);
    var dbOptions = scope.ServiceProvider.GetRequiredService<DatabaseOptions>();
    await DatabaseInitializer.InitializeAsync(scope.ServiceProvider.GetRequiredService<EarsDbContext>(),
        Path.Combine(root, builder.Configuration["CompaniesFile"] ?? "config/companies.json"), dbOptions.MigrateOnStartup);
}

app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler(); // ProblemDetails without stack traces
    app.UseHsts();
    app.UseHttpsRedirection();
}
app.UseEarsSecurityHeaders();
if (app.Environment.IsDevelopment()) app.MapOpenApi();

// The React screens (web/, built by `npm run build` into wwwroot). Any non-API path returns index.html so
// browser routes like /invoices/{id} work on refresh; unknown /api paths still return 404.
var serveWeb = File.Exists(Path.Combine(app.Environment.WebRootPath ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot"), "index.html"));
if (serveWeb)
{
    app.UseDefaultFiles();
    app.UseStaticFiles();
}
app.UseAuthentication();
app.Use(async (context, next) =>
{
    // company access for this request comes from the signed-in user's app roles
    if (context.User.Identity?.IsAuthenticated == true)
        context.RequestServices.GetRequiredService<ScopedCompanyAccess>().Set(EarsRoles.FromUser(context.User));
    await next();
});
app.UseAuthorization();
app.UseRateLimiter();
app.MapEarsEndpoints();
if (serveWeb) app.MapFallbackToFile("{*path:nonfile:regex(^(?!api/|api$|health|openapi/).*$)}", "index.html");
app.Run();

static string FindRepoRoot(string start)
{
    var dir = new DirectoryInfo(start);
    while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Ears.Extraction.slnx"))) dir = dir.Parent;
    return dir?.FullName ?? start;
}

public partial class Program;
