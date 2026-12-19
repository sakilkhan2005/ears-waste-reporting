using System.Data.Common;
using Ears.Application.Abstractions;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Ears.Infrastructure.Persistence;

/// <summary>
/// SQL Server only: on every connection open, tells the database which companies this caller may see
/// (SESSION_CONTEXT 'Companies' = "NORTHWIND,CONTOSO" or "*"). The row-level security policy reads that value.
/// Pooled connections are re-stamped on every open, so one user's access never carries over to the next.
/// </summary>
public sealed class CompanySessionInterceptor(ICompanyAccess access) : DbConnectionInterceptor
{
    private string Value => access.AllCompanies ? "*" : string.Join(",", access.Companies);

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = Create(connection);
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        await using var command = Create(connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private DbCommand Create(DbConnection connection)
    {
        var command = connection.CreateCommand();
        command.CommandText = "EXEC sp_set_session_context @key = N'Companies', @value = @companies;";
        var p = command.CreateParameter();
        p.ParameterName = "@companies";
        p.Value = Value;
        command.Parameters.Add(p);
        return command;
    }
}
