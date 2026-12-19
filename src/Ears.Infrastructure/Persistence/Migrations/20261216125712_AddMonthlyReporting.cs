using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ears.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMonthlyReporting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "Factor",
                table: "EnvironmentalActivities",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReportSnapshotId",
                table: "EnvironmentalActivities",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ReportingPeriods",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Period = table.Column<string>(type: "nvarchar(7)", maxLength: 7, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    ClosedBy = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ClosedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReopenedBy = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ReopenedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReopenReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ConcurrencyStamp = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReportingPeriods", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReportingPeriods_Companies_CompanyCode",
                        column: x => x.CompanyCode,
                        principalTable: "Companies",
                        principalColumn: "Code");
                });

            migrationBuilder.CreateTable(
                name: "ReportSnapshots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReportingPeriodId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Period = table.Column<string>(type: "nvarchar(7)", maxLength: 7, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    FileName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    BlobPath = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    Sha256 = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    TotalKg = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: false),
                    ActivityCount = table.Column<int>(type: "int", nullable: false),
                    InvoiceCount = table.Column<int>(type: "int", nullable: false),
                    RulesVersion = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    RulesDraft = table.Column<bool>(type: "bit", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReportSnapshots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReportSnapshots_ReportingPeriods_ReportingPeriodId",
                        column: x => x.ReportingPeriodId,
                        principalTable: "ReportingPeriods",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_EnvironmentalActivities_ReportSnapshotId",
                table: "EnvironmentalActivities",
                column: "ReportSnapshotId");

            migrationBuilder.CreateIndex(
                name: "IX_ReportingPeriods_CompanyCode_Period",
                table: "ReportingPeriods",
                columns: new[] { "CompanyCode", "Period" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReportSnapshots_CompanyCode_Period_Version",
                table: "ReportSnapshots",
                columns: new[] { "CompanyCode", "Period", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReportSnapshots_ReportingPeriodId",
                table: "ReportSnapshots",
                column: "ReportingPeriodId");

            migrationBuilder.AddForeignKey(
                name: "FK_EnvironmentalActivities_ReportSnapshots_ReportSnapshotId",
                table: "EnvironmentalActivities",
                column: "ReportSnapshotId",
                principalTable: "ReportSnapshots",
                principalColumn: "Id");

            if (!migrationBuilder.IsSqlServer()) return;
            // Row-level security on the new company-owned tables (see AddRowLevelSecurity)
            migrationBuilder.Sql("""
                ALTER SECURITY POLICY security.CompanyIsolation
                    ADD FILTER PREDICATE security.fn_CompanyAccess(CompanyCode) ON dbo.ReportingPeriods,
                    ADD BLOCK PREDICATE security.fn_CompanyAccess(CompanyCode) ON dbo.ReportingPeriods AFTER INSERT,
                    ADD BLOCK PREDICATE security.fn_CompanyAccess(CompanyCode) ON dbo.ReportingPeriods AFTER UPDATE,
                    ADD FILTER PREDICATE security.fn_CompanyAccess(CompanyCode) ON dbo.ReportSnapshots,
                    ADD BLOCK PREDICATE security.fn_CompanyAccess(CompanyCode) ON dbo.ReportSnapshots AFTER INSERT,
                    ADD BLOCK PREDICATE security.fn_CompanyAccess(CompanyCode) ON dbo.ReportSnapshots AFTER UPDATE;
                """);
            // Issued reports never change: no UPDATE or DELETE on snapshots, even for the app's own account.
            migrationBuilder.Sql("""
                CREATE TRIGGER dbo.TR_ReportSnapshots_Immutable ON dbo.ReportSnapshots
                AFTER UPDATE, DELETE AS
                BEGIN
                    SET NOCOUNT ON;
                    THROW 51000, 'Report snapshots are immutable: reopen the period and close it again to issue a new version.', 1;
                END
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            if (migrationBuilder.IsSqlServer())
            {
                migrationBuilder.Sql("DROP TRIGGER IF EXISTS dbo.TR_ReportSnapshots_Immutable;");
                migrationBuilder.Sql("""
                    ALTER SECURITY POLICY security.CompanyIsolation
                        DROP FILTER PREDICATE ON dbo.ReportingPeriods,
                        DROP BLOCK PREDICATE ON dbo.ReportingPeriods AFTER INSERT,
                        DROP BLOCK PREDICATE ON dbo.ReportingPeriods AFTER UPDATE,
                        DROP FILTER PREDICATE ON dbo.ReportSnapshots,
                        DROP BLOCK PREDICATE ON dbo.ReportSnapshots AFTER INSERT,
                        DROP BLOCK PREDICATE ON dbo.ReportSnapshots AFTER UPDATE;
                    """);
            }

            migrationBuilder.DropForeignKey(
                name: "FK_EnvironmentalActivities_ReportSnapshots_ReportSnapshotId",
                table: "EnvironmentalActivities");

            migrationBuilder.DropTable(
                name: "ReportSnapshots");

            migrationBuilder.DropTable(
                name: "ReportingPeriods");

            migrationBuilder.DropIndex(
                name: "IX_EnvironmentalActivities_ReportSnapshotId",
                table: "EnvironmentalActivities");

            migrationBuilder.DropColumn(
                name: "Factor",
                table: "EnvironmentalActivities");

            migrationBuilder.DropColumn(
                name: "ReportSnapshotId",
                table: "EnvironmentalActivities");
        }
    }
}
