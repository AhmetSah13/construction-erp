using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConstructionERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSupplierReturnLineCreditedAmount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "CreditedAmount",
                table: "SupplierReturnLines",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            // Backfills lines of returns already posted before residual allocation existed with
            // exactly what the previous rule credited them: their own rounded line total. INV-05C
            // is unreleased, so this only matters for a development database that ran the branch.
            migrationBuilder.Sql(
                """
                UPDATE "SupplierReturnLines" AS l
                SET "CreditedAmount" = ROUND(l."Quantity" * l."UnitPrice", 2)
                FROM "SupplierReturns" AS r
                WHERE r."Id" = l."SupplierReturnId"
                  AND r."Status" IN ('Posted', 'Reversed')
                  AND l."CreditedAmount" IS NULL;
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_SupplierReturnLines_CreditedAmount",
                table: "SupplierReturnLines",
                sql: "\"CreditedAmount\" IS NULL OR \"CreditedAmount\" >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_SupplierReturnLines_CreditedAmount",
                table: "SupplierReturnLines");

            migrationBuilder.DropColumn(
                name: "CreditedAmount",
                table: "SupplierReturnLines");
        }
    }
}
