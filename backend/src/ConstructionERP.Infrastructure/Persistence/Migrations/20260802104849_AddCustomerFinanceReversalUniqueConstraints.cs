using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConstructionERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerFinanceReversalUniqueConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CustomerReceivables_ReversalOfReceivableId",
                table: "CustomerReceivables");

            migrationBuilder.DropIndex(
                name: "IX_CustomerCollections_ReversalOfCollectionId",
                table: "CustomerCollections");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerReceivables_ReversalOfReceivableId",
                table: "CustomerReceivables",
                column: "ReversalOfReceivableId",
                unique: true,
                filter: "\"ReversalOfReceivableId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerCollections_ReversalOfCollectionId",
                table: "CustomerCollections",
                column: "ReversalOfCollectionId",
                unique: true,
                filter: "\"ReversalOfCollectionId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CustomerReceivables_ReversalOfReceivableId",
                table: "CustomerReceivables");

            migrationBuilder.DropIndex(
                name: "IX_CustomerCollections_ReversalOfCollectionId",
                table: "CustomerCollections");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerReceivables_ReversalOfReceivableId",
                table: "CustomerReceivables",
                column: "ReversalOfReceivableId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerCollections_ReversalOfCollectionId",
                table: "CustomerCollections",
                column: "ReversalOfCollectionId");
        }
    }
}
