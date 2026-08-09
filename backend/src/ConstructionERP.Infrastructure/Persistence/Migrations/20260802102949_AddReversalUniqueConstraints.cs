using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConstructionERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReversalUniqueConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SupplierPayments_ReversalOfPaymentId",
                table: "SupplierPayments");

            migrationBuilder.DropIndex(
                name: "IX_Expenses_ReversalOfExpenseId",
                table: "Expenses");

            migrationBuilder.CreateIndex(
                name: "IX_SupplierPayments_ReversalOfPaymentId",
                table: "SupplierPayments",
                column: "ReversalOfPaymentId",
                unique: true,
                filter: "\"ReversalOfPaymentId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_ReversalOfExpenseId",
                table: "Expenses",
                column: "ReversalOfExpenseId",
                unique: true,
                filter: "\"ReversalOfExpenseId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SupplierPayments_ReversalOfPaymentId",
                table: "SupplierPayments");

            migrationBuilder.DropIndex(
                name: "IX_Expenses_ReversalOfExpenseId",
                table: "Expenses");

            migrationBuilder.CreateIndex(
                name: "IX_SupplierPayments_ReversalOfPaymentId",
                table: "SupplierPayments",
                column: "ReversalOfPaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_ReversalOfExpenseId",
                table: "Expenses",
                column: "ReversalOfExpenseId");
        }
    }
}
