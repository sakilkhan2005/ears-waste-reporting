using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ears.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEnvironmentalActivities : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EnvironmentalActivities",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InvoiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InvoiceLineId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    ActivityType = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Period = table.Column<string>(type: "nvarchar(7)", maxLength: 7, nullable: false),
                    ServiceDate = table.Column<DateOnly>(type: "date", nullable: true),
                    WasteStreamId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    WasteStream = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Treatment = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    QuantityKg = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: true),
                    Unit = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Method = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    IsEstimate = table.Column<bool>(type: "bit", nullable: false),
                    Basis = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    RulesVersion = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Problem = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CalculatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EnvironmentalActivities", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EnvironmentalActivities_InvoiceLines_InvoiceLineId",
                        column: x => x.InvoiceLineId,
                        principalTable: "InvoiceLines",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EnvironmentalActivities_Invoices_InvoiceId",
                        column: x => x.InvoiceId,
                        principalTable: "Invoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EnvironmentalActivities_CompanyCode_Period",
                table: "EnvironmentalActivities",
                columns: new[] { "CompanyCode", "Period" });

            migrationBuilder.CreateIndex(
                name: "IX_EnvironmentalActivities_InvoiceId",
                table: "EnvironmentalActivities",
                column: "InvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_EnvironmentalActivities_InvoiceLineId",
                table: "EnvironmentalActivities",
                column: "InvoiceLineId");

            // Activities belong to a company like invoices: same row-level security policy.
            migrationBuilder.Sql("""
                ALTER SECURITY POLICY security.CompanyIsolation
                    ADD FILTER PREDICATE security.fn_CompanyAccess(CompanyCode) ON dbo.EnvironmentalActivities,
                    ADD BLOCK PREDICATE security.fn_CompanyAccess(CompanyCode) ON dbo.EnvironmentalActivities AFTER INSERT,
                    ADD BLOCK PREDICATE security.fn_CompanyAccess(CompanyCode) ON dbo.EnvironmentalActivities AFTER UPDATE;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER SECURITY POLICY security.CompanyIsolation
                    DROP FILTER PREDICATE ON dbo.EnvironmentalActivities,
                    DROP BLOCK PREDICATE ON dbo.EnvironmentalActivities AFTER INSERT,
                    DROP BLOCK PREDICATE ON dbo.EnvironmentalActivities AFTER UPDATE;
                """);

            migrationBuilder.DropTable(
                name: "EnvironmentalActivities");
        }
    }
}
