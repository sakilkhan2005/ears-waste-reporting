using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ears.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Azure SQL row-level security. The app sets SESSION_CONTEXT('Companies') on every connection
    /// (CompanySessionInterceptor): "*" for all companies, or a list such as "NORTHWIND,CONTOSO".
    /// Rows are visible, insertable and updatable only for those companies. Rows without a company yet
    /// (invoices waiting for a decision) are visible only with "*". With no session value nothing is visible.
    /// </summary>
    public partial class AddRowLevelSecurity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("CREATE SCHEMA security;");
            migrationBuilder.Sql("""
                CREATE FUNCTION security.fn_CompanyAccess(@CompanyCode nvarchar(20))
                RETURNS TABLE
                WITH SCHEMABINDING
                AS RETURN
                    SELECT 1 AS Allowed
                    WHERE CAST(SESSION_CONTEXT(N'Companies') AS nvarchar(400)) = N'*'
                       OR (@CompanyCode IS NOT NULL
                           AND CHARINDEX(N',' + @CompanyCode + N',', N',' + CAST(SESSION_CONTEXT(N'Companies') AS nvarchar(400)) + N',') > 0);
                """);
            migrationBuilder.Sql("""
                CREATE SECURITY POLICY security.CompanyIsolation
                    ADD FILTER PREDICATE security.fn_CompanyAccess(CompanyCode) ON dbo.Invoices,
                    ADD BLOCK PREDICATE security.fn_CompanyAccess(CompanyCode) ON dbo.Invoices AFTER INSERT,
                    ADD BLOCK PREDICATE security.fn_CompanyAccess(CompanyCode) ON dbo.Invoices AFTER UPDATE,
                    ADD FILTER PREDICATE security.fn_CompanyAccess(CompanyCode) ON dbo.InvoiceLines,
                    ADD BLOCK PREDICATE security.fn_CompanyAccess(CompanyCode) ON dbo.InvoiceLines AFTER INSERT,
                    ADD BLOCK PREDICATE security.fn_CompanyAccess(CompanyCode) ON dbo.InvoiceLines AFTER UPDATE,
                    ADD FILTER PREDICATE security.fn_CompanyAccess(CompanyCode) ON dbo.Documents,
                    ADD BLOCK PREDICATE security.fn_CompanyAccess(CompanyCode) ON dbo.Documents AFTER INSERT
                WITH (STATE = ON);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP SECURITY POLICY IF EXISTS security.CompanyIsolation;");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS security.fn_CompanyAccess;");
            migrationBuilder.Sql("DROP SCHEMA IF EXISTS security;");
        }
    }
}
