using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConstructionERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSupplierReturnWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SupplierReturnId",
                table: "FinancialMovements",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinancialMovements_SupplierReturnId_Kind",
                table: "FinancialMovements",
                columns: new[] { "SupplierReturnId", "Kind" },
                unique: true,
                filter: "\"SupplierReturnId\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_FinancialMovements_SupplierReturn_MatchesKind",
                table: "FinancialMovements",
                sql: "(\"Kind\" IN ('SupplierReturnCredit', 'SupplierReturnCreditReversal'))\n    = (\"SupplierReturnId\" IS NOT NULL)\nAND (\"Kind\" NOT IN ('SupplierReturnCredit', 'SupplierReturnCreditReversal')\n    OR \"ExpenseId\" IS NOT NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_FinancialMovements_SupplierReturns_SupplierReturnId",
                table: "FinancialMovements",
                column: "SupplierReturnId",
                principalTable: "SupplierReturns",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_FinancialMovements_SupplierReturns_SupplierReturnId",
                table: "FinancialMovements");

            migrationBuilder.DropIndex(
                name: "IX_FinancialMovements_SupplierReturnId_Kind",
                table: "FinancialMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FinancialMovements_SupplierReturn_MatchesKind",
                table: "FinancialMovements");

            migrationBuilder.DropColumn(
                name: "SupplierReturnId",
                table: "FinancialMovements");
        }
    }
}
