using Ears.Domain.Companies;
using Ears.Infrastructure.Configuration;
using Microsoft.EntityFrameworkCore;

namespace Ears.Infrastructure.Persistence;

/// <summary>Creates or upgrades the database and seeds companies and vendor accounts from config/companies.json.</summary>
public static class DatabaseInitializer
{
    /// <param name="migrate">
    /// SQL Server only. True: apply migrations at start-up (development). False (production): migrations are applied by
    /// the deployment pipeline with an admin identity, so the app's own identity needs only read/write rights.
    /// </param>
    public static async Task InitializeAsync(EarsDbContext db, string? companiesJsonPath, bool migrate = true, CancellationToken cancellationToken = default)
    {
        if (db.Database.IsSqlServer())
        {
            if (migrate) await db.Database.MigrateAsync(cancellationToken);
            else if ((await db.Database.GetPendingMigrationsAsync(cancellationToken)).ToList() is { Count: > 0 } pending)
                throw new InvalidOperationException($"The database is missing migrations ({string.Join(", ", pending)}). Run the deployment's migration step first.");
        }
        else
        {
            await db.Database.EnsureCreatedAsync(cancellationToken); // SQLite dev database: schema from the model
            await CheckSqliteSchemaAsync(db, cancellationToken);
        }

        if (companiesJsonPath is null || !File.Exists(companiesJsonPath)) return;
        var directory = CompanyDirectory.Load(companiesJsonPath);

        var known = await db.Companies.Select(c => c.Code).ToListAsync(cancellationToken);
        db.Companies.AddRange(directory.Companies.Where(c => !known.Contains(c.Code)));

        var accounts = await db.VendorAccounts.Select(a => a.VendorName + "|" + a.AccountNumber).ToListAsync(cancellationToken);
        db.VendorAccounts.AddRange(directory.VendorAccounts.Where(a => !accounts.Contains(a.VendorName + "|" + a.AccountNumber)));
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// EnsureCreated never changes an existing SQLite file, so a dev database made by an older version lacks newer
    /// tables or columns. Stop with a clear message instead of failing later on a missing table or column.
    /// </summary>
    private static async Task CheckSqliteSchemaAsync(EarsDbContext db, CancellationToken cancellationToken)
    {
        var connection = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            foreach (var entity in db.Model.GetEntityTypes())
            {
                var table = entity.GetTableName();
                if (table is null) continue;
                await using var command = connection.CreateCommand();
                command.CommandText = $"SELECT name FROM pragma_table_info('{table.Replace("'", "''")}')";
                var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
                    while (await reader.ReadAsync(cancellationToken)) columns.Add(reader.GetString(0));
                var store = Microsoft.EntityFrameworkCore.Metadata.StoreObjectIdentifier.Table(table, entity.GetSchema());
                var missing = entity.GetProperties().Select(p => p.GetColumnName(store)).Where(c => c is not null && !columns.Contains(c)).ToList();
                if (columns.Count == 0 || missing.Count > 0)
                    throw new InvalidOperationException(
                        $"The development database ({connection.DataSource}) was created by an older EARS version " +
                        $"(table {table} is missing{(columns.Count == 0 ? "" : " columns " + string.Join(", ", missing))}). " +
                        "Stop the API, delete the 'data' folder (development test data only) and start again.");
            }
        }
        finally { await db.Database.CloseConnectionAsync(); }
    }
}
