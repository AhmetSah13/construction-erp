using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConstructionERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOpeningPositionSettlement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_FinancialMovements_FinancialOpeningEntryId",
                table: "FinancialMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FinancialMovements_OpeningEntry_MatchesKind",
                table: "FinancialMovements");

            migrationBuilder.AlterColumn<Guid>(
                name: "ExpenseId",
                table: "SupplierPayments",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "SupplierOpeningEntryId",
                table: "SupplierPayments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "CustomerReceivableId",
                table: "CustomerCollections",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "CustomerOpeningEntryId",
                table: "CustomerCollections",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_SupplierPayments_SupplierOpeningEntryId_Settlement",
                table: "SupplierPayments",
                columns: new[] { "SupplierOpeningEntryId", "Status", "ReversalOfPaymentId" },
                filter: "\"SupplierOpeningEntryId\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SupplierPayments_ExactlyOneTarget",
                table: "SupplierPayments",
                sql: "(\"ExpenseId\" IS NOT NULL) <> (\"SupplierOpeningEntryId\" IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialMovements_FinancialOpeningEntryId",
                table: "FinancialMovements",
                column: "FinancialOpeningEntryId",
                unique: true,
                filter: "\"FinancialOpeningEntryId\" IS NOT NULL\nAND \"Kind\" IN ('SupplierOpeningPayable', 'SupplierOpeningPayableReversal',\n               'CustomerOpeningReceivable', 'CustomerOpeningReceivableReversal',\n               'FinancialAccountOpeningBalance',\n               'FinancialAccountOpeningBalanceReversal')");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialMovements_FinancialOpeningEntryId_Kind",
                table: "FinancialMovements",
                columns: new[] { "FinancialOpeningEntryId", "Kind" },
                filter: "\"FinancialOpeningEntryId\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_FinancialMovements_OpeningEntry_MatchesKind",
                table: "FinancialMovements",
                sql: "CASE\n    WHEN \"Kind\" IN ('SupplierOpeningPayable', 'SupplierOpeningPayableReversal',\n                    'CustomerOpeningReceivable',\n                    'CustomerOpeningReceivableReversal',\n                    'FinancialAccountOpeningBalance',\n                    'FinancialAccountOpeningBalanceReversal')\n        THEN \"FinancialOpeningEntryId\" IS NOT NULL\n    WHEN \"Kind\" IN ('SupplierPaymentSettlement',\n                    'SupplierPaymentSettlementReversal',\n                    'CustomerCollectionSettlement',\n                    'CustomerCollectionSettlementReversal')\n        THEN TRUE\n    ELSE \"FinancialOpeningEntryId\" IS NULL\nEND");

            migrationBuilder.AddCheckConstraint(
                name: "CK_FinancialMovements_Settlement_HasOneSource",
                table: "FinancialMovements",
                sql: "(\"Kind\" NOT IN ('SupplierPaymentSettlement',\n                'SupplierPaymentSettlementReversal')\n    OR ((\"ExpenseId\" IS NOT NULL) <> (\"FinancialOpeningEntryId\" IS NOT NULL)))\nAND (\"Kind\" NOT IN ('CustomerCollectionSettlement',\n                    'CustomerCollectionSettlementReversal')\n    OR ((\"CustomerReceivableId\" IS NOT NULL)\n        <> (\"FinancialOpeningEntryId\" IS NOT NULL)))");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerCollections_CustomerOpeningEntryId_Settlement",
                table: "CustomerCollections",
                columns: new[] { "CustomerOpeningEntryId", "Status", "ReversalOfCollectionId" },
                filter: "\"CustomerOpeningEntryId\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CustomerCollections_ExactlyOneTarget",
                table: "CustomerCollections",
                sql: "(\"CustomerReceivableId\" IS NOT NULL) <> (\"CustomerOpeningEntryId\" IS NOT NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_CustomerCollections_FinancialOpeningEntries_CustomerOpening~",
                table: "CustomerCollections",
                column: "CustomerOpeningEntryId",
                principalTable: "FinancialOpeningEntries",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_SupplierPayments_FinancialOpeningEntries_SupplierOpeningEnt~",
                table: "SupplierPayments",
                column: "SupplierOpeningEntryId",
                principalTable: "FinancialOpeningEntries",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CustomerCollections_FinancialOpeningEntries_CustomerOpening~",
                table: "CustomerCollections");

            migrationBuilder.DropForeignKey(
                name: "FK_SupplierPayments_FinancialOpeningEntries_SupplierOpeningEnt~",
                table: "SupplierPayments");

            migrationBuilder.DropIndex(
                name: "IX_SupplierPayments_SupplierOpeningEntryId_Settlement",
                table: "SupplierPayments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SupplierPayments_ExactlyOneTarget",
                table: "SupplierPayments");

            migrationBuilder.DropIndex(
                name: "IX_FinancialMovements_FinancialOpeningEntryId",
                table: "FinancialMovements");

            migrationBuilder.DropIndex(
                name: "IX_FinancialMovements_FinancialOpeningEntryId_Kind",
                table: "FinancialMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FinancialMovements_OpeningEntry_MatchesKind",
                table: "FinancialMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FinancialMovements_Settlement_HasOneSource",
                table: "FinancialMovements");

            migrationBuilder.DropIndex(
                name: "IX_CustomerCollections_CustomerOpeningEntryId_Settlement",
                table: "CustomerCollections");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CustomerCollections_ExactlyOneTarget",
                table: "CustomerCollections");

            migrationBuilder.DropColumn(
                name: "SupplierOpeningEntryId",
                table: "SupplierPayments");

            migrationBuilder.DropColumn(
                name: "CustomerOpeningEntryId",
                table: "CustomerCollections");

            migrationBuilder.AlterColumn<Guid>(
                name: "ExpenseId",
                table: "SupplierPayments",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "CustomerReceivableId",
                table: "CustomerCollections",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinancialMovements_FinancialOpeningEntryId",
                table: "FinancialMovements",
                column: "FinancialOpeningEntryId",
                unique: true,
                filter: "\"FinancialOpeningEntryId\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_FinancialMovements_OpeningEntry_MatchesKind",
                table: "FinancialMovements",
                sql: "(\"Kind\" IN ('SupplierOpeningPayable', 'SupplierOpeningPayableReversal',\n            'CustomerOpeningReceivable', 'CustomerOpeningReceivableReversal',\n            'FinancialAccountOpeningBalance',\n            'FinancialAccountOpeningBalanceReversal'))\n    = (\"FinancialOpeningEntryId\" IS NOT NULL)");
        }
    }
}
