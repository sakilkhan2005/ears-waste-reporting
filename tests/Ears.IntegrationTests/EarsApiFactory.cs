using System.Net.Http.Headers;
using Ears.Api.Worker;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Ears.IntegrationTests;

/// <summary>
/// The real API with a fresh SQLite database, a temp folder for files, the replay engine (saved Content Understanding
/// output for the 7 test invoices) and development sign-in. The worker loop is off; tests run the queue explicitly.
/// </summary>
/// <param name="sqlServer">Optional SQL Server connection string (without Database=): runs on SQL Server with row-level security.</param>
public sealed class EarsApiFactory(string? sqlServer = null) : WebApplicationFactory<Program>
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ears-it-" + Guid.NewGuid().ToString("N"));
    public string? SqlConnectionString { get; } = sqlServer is null ? null : $"{sqlServer.TrimEnd(';')};Database=EarsTest_{Guid.NewGuid():N}";

    public static string Root { get; } = FindRoot();
    public static string InvoicesFolder => Path.Combine(Root, "samples", "invoices");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        Directory.CreateDirectory(_dir);
        builder.UseEnvironment("Development");
        builder.UseSetting("Auth:Mode", "Development");
        builder.UseSetting("Database:Provider", SqlConnectionString is null ? "Sqlite" : "SqlServer");
        builder.UseSetting("Database:ConnectionString", SqlConnectionString ?? $"Data Source={Path.Combine(_dir, "ears.db")}");
        builder.UseSetting("Storage:Provider", "Local");
        builder.UseSetting("Storage:LocalFolder", Path.Combine(_dir, "documents"));
        builder.UseSetting("Extraction:Engines:0", "replay");
        builder.UseSetting("Extraction:Engines:1", "");
        builder.UseSetting("Extraction:Engines:2", "");
        builder.UseSetting("Jobs:RunWorker", "false");
        builder.UseSetting("Jobs:RetryDelay", "00:00:00");
        foreach (var (key, value) in Settings) builder.UseSetting(key, value);
        if (ExtraServices is not null) builder.ConfigureServices(ExtraServices);
    }

    /// <summary>Extra settings applied after the defaults above (e.g. Auth:Mode=EntraId).</summary>
    public Dictionary<string, string?> Settings { get; } = [];
    public Action<IServiceCollection>? ExtraServices { get; init; }

    public Task<int> RunQueueAsync() =>
        JobWorker.RunOnceAsync(Services.GetRequiredService<IServiceScopeFactory>(), "test-worker", CancellationToken.None);

    /// <summary>A client signed in as a user with the given app roles (null = developer with all roles).</summary>
    public HttpClient ClientAs(string? roles = null, string user = "tester@local")
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Dev-User", user);
        if (roles is not null) client.DefaultRequestHeaders.Add("X-Dev-Roles", roles);
        return client;
    }

    public static MultipartFormDataContent Files(IEnumerable<string> paths, string? companyCode = null)
    {
        var form = new MultipartFormDataContent();
        foreach (var path in paths)
        {
            var content = new ByteArrayContent(File.ReadAllBytes(path));
            content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(content, "files", Path.GetFileName(path));
        }
        if (companyCode is not null) form.Add(new StringContent(companyCode), "companyCode");
        return form;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Ears.Extraction.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("Repository root not found");
    }
}
