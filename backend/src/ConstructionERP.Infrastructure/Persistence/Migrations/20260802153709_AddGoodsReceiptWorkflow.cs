using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConstructionERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddGoodsReceiptWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ExpenseId",
                table: "GoodsReceipts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceDocumentId",
                table: "Expenses",
                type: "uuid",
                nullable: true);

            // Legacy rows predate owned-source identity. They must become Manual with a null
            // SourceDocumentId so CK_Expenses_SourceIdentity accepts them. An empty-string
            // default leaves SourceDocumentId NULL and fails the check on upgrade databases.
            migrationBuilder.AddColumn<string>(
                name: "SourceType",
                table: "Expenses",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "Manual");

            migrationBuilder.Sql(
                """
                UPDATE "Expenses"
                SET "SourceType" = 'Manual'
                WHERE "SourceDocumentId" IS NULL
                  AND "SourceType" <> 'Manual';
                """);

            migrationBuilder.CreateIndex(
                name: "UX_GoodsReceipts_ExpenseId",
                table: "GoodsReceipts",
                column: "ExpenseId",
                unique: true,
                filter: "\"ExpenseId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_Expenses_SourceType_SourceDocumentId",
                table: "Expenses",
                columns: new[] { "SourceType", "SourceDocumentId" },
                unique: true,
                filter: "\"SourceDocumentId\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Expenses_SourceIdentity",
                table: "Expenses",
                sql: "((\"SourceType\" = 'Manual' AND \"SourceDocumentId\" IS NULL) OR (\"SourceType\" <> 'Manual' AND \"SourceDocumentId\" IS NOT NULL))");

            migrationBuilder.AddForeignKey(
                name: "FK_GoodsReceipts_Expenses_ExpenseId",
                table: "GoodsReceipts",
                column: "ExpenseId",
                principalTable: "Expenses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_GoodsReceipts_Expenses_ExpenseId",
                table: "GoodsReceipts");

            migrationBuilder.DropIndex(
                name: "UX_GoodsReceipts_ExpenseId",
                table: "GoodsReceipts");

            migrationBuilder.DropIndex(
                name: "UX_Expenses_SourceType_SourceDocumentId",
                table: "Expenses");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Expenses_SourceIdentity",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "ExpenseId",
                table: "GoodsReceipts");

            migrationBuilder.DropColumn(
                name: "SourceDocumentId",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "SourceType",
                table: "Expenses");
        }
    }
}
