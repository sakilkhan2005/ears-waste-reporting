using Ears.Application.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Ears.Infrastructure.Persistence;

/// <summary>Used only by "dotnet ef migrations add": migrations are generated for SQL Server (Azure SQL).</summary>
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<EarsDbContext>
{
    public EarsDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<EarsDbContext>().UseSqlServer("Server=localhost;Database=Ears;Trusted_Connection=True;TrustServerCertificate=True").Options,
            FixedCompanyAccess.System);
}
