using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ears.Api.Endpoints;
using Microsoft.Data.SqlClient;

namespace Ears.IntegrationTests;

/// <summary>Runs only when EARS_TEST_SQLSERVER is set, e.g. "Server=localhost;User Id=sa;Password=...;TrustServerCertificate=True".</summary>
public sealed class SqlServerFactAttribute : FactAttribute
{
    public static string? ConnectionString => Environment.GetEnvironmentVariable("EARS_TEST_SQLSERVER");
    public SqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(ConnectionString)) Skip = "Set EARS_TEST_SQLSERVER to run the SQL Server / row-level security tests.";
    }
}

/// <summary>Same flow on SQL Server: migrations, row-level security, and the queue's concurrency stamp.</summary>
public class SqlServerTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [SqlServerFact]
    public async Task End_to_end_on_sql_server_with_row_level_security()
    {
        using var factory = new EarsApiFactory(SqlServerFactAttribute.ConnectionString);
        var admin = factory.ClientAs();
        var files = Directory.GetFiles(EarsApiFactory.InvoicesFolder, "*.pdf");
        Assert.Equal(HttpStatusCode.Accepted, (await admin.PostAsync("/api/documents", EarsApiFactory.Files(files))).StatusCode);
        Assert.Equal(7, await factory.RunQueueAsync());

        var all = await admin.GetFromJsonAsync<List<InvoiceSummaryDto>>("/api/invoices", Json);
        Assert.NotNull(all);
        Assert.Equal(6, all.Count(i => i.Status == "Ready"));
        Assert.Equal(163, all.Single(i => i.InvoiceNumber == "2452151").LineCount);

        var contoso = factory.ClientAs("Company.CONTOSO");
        Assert.Equal(3, (await contoso.GetFromJsonAsync<List<InvoiceSummaryDto>>("/api/invoices", Json))!.Count);

        // The database itself enforces the separation, without the app's query filters:
        Assert.Equal(7, await CountAsync(factory.SqlConnectionString!, "*", "SELECT COUNT(*) FROM dbo.Invoices"));
        Assert.Equal(3, await CountAsync(factory.SqlConnectionString!, "CONTOSO", "SELECT COUNT(*) FROM dbo.Invoices"));
        Assert.Equal(3, await CountAsync(factory.SqlConnectionString!, "NORTHWIND", "SELECT COUNT(*) FROM dbo.Invoices"));
        Assert.Equal(0, await CountAsync(factory.SqlConnectionString!, null, "SELECT COUNT(*) FROM dbo.Invoices"));
        Assert.Equal(163 + 10 + 3, await CountAsync(factory.SqlConnectionString!, "CONTOSO", "SELECT COUNT(*) FROM dbo.InvoiceLines"));

        // and blocks writing a row into a company you do not have
        var ex = await Assert.ThrowsAsync<SqlException>(() => CountAsync(factory.SqlConnectionString!, "CONTOSO",
            "UPDATE dbo.Invoices SET CompanyCode = 'NORTHWIND' WHERE CompanyCode = 'CONTOSO'; SELECT 0"));
        Assert.Contains("BLOCK predicate", ex.Message, StringComparison.OrdinalIgnoreCase);

        // step 5: the kg activities are separated the same way (NorthgateMedical 93 + BPR 5 + Summit 3 for CONTOSO)
        Assert.Equal(93 + 5 + 3, await CountAsync(factory.SqlConnectionString!, "CONTOSO", "SELECT COUNT(*) FROM dbo.EnvironmentalActivities"));
        Assert.Equal(0, await CountAsync(factory.SqlConnectionString!, null, "SELECT COUNT(*) FROM dbo.EnvironmentalActivities"));
        var blocked = await Assert.ThrowsAsync<SqlException>(() => CountAsync(factory.SqlConnectionString!, "CONTOSO",
            "UPDATE dbo.EnvironmentalActivities SET CompanyCode = 'NORTHWIND' WHERE CompanyCode = 'CONTOSO'; SELECT 0"));
        Assert.Contains("BLOCK predicate", blocked.Message, StringComparison.OrdinalIgnoreCase);
        var report = await contoso.GetFromJsonAsync<WasteReport>("/api/reports/waste", Json);
        Assert.All(report!.Rows, r => Assert.Equal("CONTOSO", r.CompanyCode));
        Assert.Equal(31482.6m + 785m + 2784m, report.TotalKg);

        // step 7: close a month on SQL Server; the snapshot is company-separated and cannot be changed or deleted
        var summit = all.Single(i => i.VendorName!.StartsWith("Summit"));
        (await admin.PostAsJsonAsync($"/api/invoices/{summit.Id}/approve", new ApproveRequest(null))).EnsureSuccessStatusCode();
        var closed = await admin.PostAsJsonAsync("/api/periods/CONTOSO/2025-04/close", new CloseRequest(null));
        closed.EnsureSuccessStatusCode();
        Assert.Equal(1, await CountAsync(factory.SqlConnectionString!, "CONTOSO", "SELECT COUNT(*) FROM dbo.ReportSnapshots"));
        Assert.Equal(0, await CountAsync(factory.SqlConnectionString!, "NORTHWIND", "SELECT COUNT(*) FROM dbo.ReportSnapshots"));
        Assert.Equal(3, await CountAsync(factory.SqlConnectionString!, "*", "SELECT COUNT(*) FROM dbo.EnvironmentalActivities WHERE ReportSnapshotId IS NOT NULL"));
        var immutable = await Assert.ThrowsAsync<SqlException>(() => CountAsync(factory.SqlConnectionString!, "*",
            "UPDATE dbo.ReportSnapshots SET TotalKg = 1; SELECT 0"));
        Assert.Contains("immutable", immutable.Message, StringComparison.OrdinalIgnoreCase);
        await Assert.ThrowsAsync<SqlException>(() => CountAsync(factory.SqlConnectionString!, "*", "DELETE FROM dbo.ReportSnapshots; SELECT 0"));
        (await admin.PostAsJsonAsync("/api/periods/CONTOSO/2025-04/reopen", new ReopenRequest("test"))).EnsureSuccessStatusCode();
        Assert.Equal(2, (await (await admin.PostAsJsonAsync("/api/periods/CONTOSO/2025-04/close", new CloseRequest(null))).Content.ReadFromJsonAsync<SnapshotDto>(Json))!.Version);
    }

    private static async Task<int> CountAsync(string connectionString, string? companies, string sql)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        if (companies is not null)
        {
            await using var set = new SqlCommand("EXEC sp_set_session_context @key = N'Companies', @value = @v;", connection);
            set.Parameters.AddWithValue("@v", companies);
            await set.ExecuteNonQueryAsync();
        }
        await using var command = new SqlCommand(sql, connection);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }
}
