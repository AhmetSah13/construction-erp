using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConstructionERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFinancialAccountsAndPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_FinancialMovements_ExpenseId_Kind",
                table: "FinancialMovements");

            migrationBuilder.AddColumn<Guid>(
                name: "FinancialAccountId",
                table: "FinancialMovements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PaymentId",
                table: "FinancialMovements",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FinancialAccounts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    NormalizedCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    IsArchived = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinancialAccounts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SupplierPayments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PaymentNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ExpenseId = table.Column<Guid>(type: "uuid", nullable: false),
                    SupplierPartyId = table.Column<Guid>(type: "uuid", nullable: false),
                    FinancialAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    PaymentDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ReversalOfPaymentId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PostedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReversedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupplierPayments", x => x.Id);
                    table.CheckConstraint("CK_SupplierPayments_Amount_Positive", "\"Amount\" > 0");
                    table.ForeignKey(
                        name: "FK_SupplierPayments_Expenses_ExpenseId",
                        column: x => x.ExpenseId,
                        principalTable: "Expenses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupplierPayments_FinancialAccounts_FinancialAccountId",
                        column: x => x.FinancialAccountId,
                        principalTable: "FinancialAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupplierPayments_Parties_SupplierPartyId",
                        column: x => x.SupplierPartyId,
                        principalTable: "Parties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupplierPayments_SupplierPayments_ReversalOfPaymentId",
                        column: x => x.ReversalOfPaymentId,
                        principalTable: "SupplierPayments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FinancialMovements_ExpenseId",
                table: "FinancialMovements",
                column: "ExpenseId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialMovements_ExpenseId_Kind_ExpenseEffects",
                table: "FinancialMovements",
                columns: new[] { "ExpenseId", "Kind" },
                unique: true,
                filter: "\"Kind\" IN ('SupplierExpenseLiability', 'SupplierExpenseLiabilityReversal')");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialMovements_FinancialAccountId_ValueDate",
                table: "FinancialMovements",
                columns: new[] { "FinancialAccountId", "ValueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_FinancialMovements_PaymentId_Kind",
                table: "FinancialMovements",
                columns: new[] { "PaymentId", "Kind" },
                unique: true,
                filter: "\"PaymentId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialAccounts_IsArchived_Type",
                table: "FinancialAccounts",
                columns: new[] { "IsArchived", "Type" });

            migrationBuilder.CreateIndex(
                name: "IX_FinancialAccounts_NormalizedCode",
                table: "FinancialAccounts",
                column: "NormalizedCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SupplierPayments_ExpenseId",
                table: "SupplierPayments",
                column: "ExpenseId");

            migrationBuilder.CreateIndex(
                name: "IX_SupplierPayments_FinancialAccountId",
                table: "SupplierPayments",
                column: "FinancialAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_SupplierPayments_PaymentNumber",
                table: "SupplierPayments",
                column: "PaymentNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SupplierPayments_ReversalOfPaymentId",
                table: "SupplierPayments",
                column: "ReversalOfPaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_SupplierPayments_Status_PaymentDate",
                table: "SupplierPayments",
                columns: new[] { "Status", "PaymentDate" });

            migrationBuilder.CreateIndex(
                name: "IX_SupplierPayments_SupplierPartyId",
                table: "SupplierPayments",
                column: "SupplierPartyId");

            migrationBuilder.AddForeignKey(
                name: "FK_FinancialMovements_FinancialAccounts_FinancialAccountId",
                table: "FinancialMovements",
                column: "FinancialAccountId",
                principalTable: "FinancialAccounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_FinancialMovements_SupplierPayments_PaymentId",
                table: "FinancialMovements",
                column: "PaymentId",
                principalTable: "SupplierPayments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_FinancialMovements_FinancialAccounts_FinancialAccountId",
                table: "FinancialMovements");

            migrationBuilder.DropForeignKey(
                name: "FK_FinancialMovements_SupplierPayments_PaymentId",
                table: "FinancialMovements");

            migrationBuilder.DropTable(
                name: "SupplierPayments");

            migrationBuilder.DropTable(
                name: "FinancialAccounts");

            migrationBuilder.DropIndex(
                name: "IX_FinancialMovements_ExpenseId",
                table: "FinancialMovements");

            migrationBuilder.DropIndex(
                name: "IX_FinancialMovements_ExpenseId_Kind_ExpenseEffects",
                table: "FinancialMovements");

            migrationBuilder.DropIndex(
                name: "IX_FinancialMovements_FinancialAccountId_ValueDate",
                table: "FinancialMovements");

            migrationBuilder.DropIndex(
                name: "IX_FinancialMovements_PaymentId_Kind",
                table: "FinancialMovements");

            migrationBuilder.DropColumn(
                name: "FinancialAccountId",
                table: "FinancialMovements");

            migrationBuilder.DropColumn(
                name: "PaymentId",
                table: "FinancialMovements");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialMovements_ExpenseId_Kind",
                table: "FinancialMovements",
                columns: new[] { "ExpenseId", "Kind" },
                unique: true);
        }
    }
}
