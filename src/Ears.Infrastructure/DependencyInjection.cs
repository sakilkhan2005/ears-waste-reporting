using Ears.Application.Abstractions;
using Ears.Application.Calculation;
using Ears.Infrastructure.Configuration;
using Ears.Infrastructure.Engines;
using Ears.Infrastructure.Jobs;
using Ears.Infrastructure.Persistence;
using Ears.Infrastructure.Reporting;
using Ears.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ears.Infrastructure;

public sealed class DatabaseOptions
{
    /// <summary>"Sqlite" (developer PC, no install) or "SqlServer" (Azure SQL).</summary>
    public string Provider { get; set; } = "Sqlite";
    public string ConnectionString { get; set; } = "Data Source=data/ears-dev.db";
    /// <summary>Apply EF migrations when the app starts (SQL Server). False in production: the pipeline migrates.</summary>
    public bool MigrateOnStartup { get; set; } = true;
}

public sealed class CalculationOptions
{
    /// <summary>The versioned rules file (bin weights, waste streams, exclusions). Relative paths are from the repo root.</summary>
    public string RulesFile { get; set; } = "config/calculation-rules.json";
}

public static class DependencyInjection
{
    /// <summary>
    /// Registers database, storage, engines, queue and services. The caller must register <see cref="ICompanyAccess"/>
    /// (scoped): the API derives it from the signed-in user, the worker uses system access.
    /// </summary>
    public static IServiceCollection AddEarsInfrastructure(this IServiceCollection services, IConfiguration config, string contentRoot)
    {
        var db = config.GetSection("Database").Get<DatabaseOptions>() ?? new();
        var storage = config.GetSection("Storage").Get<StorageOptions>() ?? new();
        var extraction = config.GetSection("Extraction").Get<ExtractionOptions>() ?? new();
        var jobs = config.GetSection("Jobs").Get<JobOptions>() ?? new();
        var di = config.GetSection("DocumentIntelligence").Get<DocumentIntelligenceOptions>() ?? new();
        var cu = config.GetSection("ContentUnderstanding").Get<ContentUnderstandingOptions>() ?? new();
        var calculation = config.GetSection("Calculation").Get<CalculationOptions>() ?? new();
        var reporting = config.GetSection("Reporting").Get<ReportingOptions>() ?? new();

        services.AddSingleton(db);
        services.AddSingleton(jobs);
        services.AddSingleton(TimeProvider.System);

        services.AddScoped<CompanySessionInterceptor>();
        services.AddDbContext<EarsDbContext>((sp, options) =>
        {
            if (db.Provider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
                options.UseSqlServer(db.ConnectionString, sql => sql.EnableRetryOnFailure())
                       .AddInterceptors(sp.GetRequiredService<CompanySessionInterceptor>());
            else
                options.UseSqlite(Rooted(db.ConnectionString, contentRoot));
        });

        services.AddSingleton<IDocumentStore>(storage.Provider.Equals("Blob", StringComparison.OrdinalIgnoreCase)
            ? new BlobDocumentStore(storage)
            : new LocalDocumentStore(Path.Combine(contentRoot, storage.LocalFolder)));

        services.AddSingleton(_ =>
        {
            var engines = new List<IDocumentAnalysisEngine>();
            var names = extraction.Engines.Where(e => !string.IsNullOrWhiteSpace(e)).Select(e => e.Trim().ToLowerInvariant()).Distinct().ToList();
            if (names.Count == 0) names = ["cu", "di"];
            foreach (var name in names)
            {
                if (name == "cu" && cu.IsConfigured) engines.Add(new ContentUnderstandingEngine(cu));
                if (name == "di" && di.IsConfigured) engines.Add(new DocumentIntelligenceEngine(di));
                if (name == "replay")
                    engines.Add(new RecordedEngine(Path.Combine(contentRoot, extraction.ReplayFolder), "Replay",
                        Path.Combine(contentRoot, extraction.ReplayInvoicesFolder)));
            }
            return new EngineChain(engines);
        });

        var rulesFile = Path.IsPathRooted(calculation.RulesFile) ? calculation.RulesFile : Path.Combine(contentRoot, calculation.RulesFile);
        services.AddSingleton(_ => CalculationRules.Load(rulesFile));
        services.AddSingleton<WasteCalculator>();

        services.AddScoped<DocumentIntakeService>();
        services.AddScoped<JobQueue>();
        services.AddScoped<DocumentProcessor>();
        services.AddScoped<ReviewService>();
        services.AddScoped<CalculationService>();
        services.AddSingleton(reporting);
        services.AddScoped<MonthlyReportService>();
        return services;
    }

    /// <summary>SQLite paths are relative to the app folder, so the dev database lands in a predictable place.</summary>
    private static string Rooted(string connectionString, string root)
    {
        const string key = "Data Source=";
        if (!connectionString.StartsWith(key, StringComparison.OrdinalIgnoreCase)) return connectionString;
        var path = connectionString[key.Length..].Split(';')[0];
        if (Path.IsPathRooted(path) || path.StartsWith(':')) return connectionString;
        var full = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        return key + full + connectionString[(key.Length + path.Length)..];
    }
}
