using System;
using ConstructionERP.Domain.Finance;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConstructionERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMaterialSalesAndCustomerReturns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CustomerReturnId",
                table: "FinancialMovements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceDocumentId",
                table: "CustomerReceivables",
                type: "uuid",
                nullable: true);

            // Every existing receivable predates this column and was created through the ordinary
            // Finance flow, so it backfills as Manual — never MaterialSale — exactly like the
            // AddGoodsReceiptWorkflow migration backfilled legacy expenses as SourceType.Manual.
            migrationBuilder.AddColumn<string>(
                name: "SourceType",
                table: "CustomerReceivables",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: nameof(CustomerReceivableSourceType.Manual));

            migrationBuilder.CreateTable(
                name: "MaterialSales",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SaleNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    CustomerPartyId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    WarehouseId = table.Column<Guid>(type: "uuid", nullable: false),
                    SaleDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ExternalReference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CashAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    FinancialAccountId = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PostedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReversedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CustomerReceivableId = table.Column<Guid>(type: "uuid", nullable: true),
                    CustomerCollectionId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MaterialSales", x => x.Id);
                    table.CheckConstraint("CK_MaterialSales_CashAmount", "\"CashAmount\" >= 0");
                    table.CheckConstraint("CK_MaterialSales_FinancialAccountWithCash", "(\"CashAmount\" > 0 AND \"FinancialAccountId\" IS NOT NULL) OR (\"CashAmount\" = 0 AND \"FinancialAccountId\" IS NULL)");
                    table.CheckConstraint("CK_MaterialSales_ReceivableTogetherWithPosted", "(\"Status\" = 'Draft' AND \"CustomerReceivableId\" IS NULL) OR (\"Status\" <> 'Draft' AND \"CustomerReceivableId\" IS NOT NULL)");
                    table.CheckConstraint("CK_MaterialSales_StatusTimestamps", "((\"Status\" = 'Draft' AND \"PostedAtUtc\" IS NULL AND \"ReversedAtUtc\" IS NULL) OR (\"Status\" = 'Posted' AND \"PostedAtUtc\" IS NOT NULL AND \"ReversedAtUtc\" IS NULL) OR (\"Status\" = 'Reversed' AND \"PostedAtUtc\" IS NOT NULL AND \"ReversedAtUtc\" IS NOT NULL))");
                    table.ForeignKey(
                        name: "FK_MaterialSales_CustomerCollections_CustomerCollectionId",
                        column: x => x.CustomerCollectionId,
                        principalTable: "CustomerCollections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MaterialSales_CustomerReceivables_CustomerReceivableId",
                        column: x => x.CustomerReceivableId,
                        principalTable: "CustomerReceivables",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MaterialSales_FinancialAccounts_FinancialAccountId",
                        column: x => x.FinancialAccountId,
                        principalTable: "FinancialAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MaterialSales_Parties_CustomerPartyId",
                        column: x => x.CustomerPartyId,
                        principalTable: "Parties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MaterialSales_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MaterialSales_Warehouses_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CustomerReturns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReturnNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    MaterialSaleId = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerPartyId = table.Column<Guid>(type: "uuid", nullable: false),
                    WarehouseId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReturnDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PostedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReversedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerReturns", x => x.Id);
                    table.CheckConstraint("CK_CustomerReturns_StatusTimestamps", "((\"Status\" = 'Draft' AND \"PostedAtUtc\" IS NULL AND \"ReversedAtUtc\" IS NULL) OR (\"Status\" = 'Posted' AND \"PostedAtUtc\" IS NOT NULL AND \"ReversedAtUtc\" IS NULL) OR (\"Status\" = 'Reversed' AND \"PostedAtUtc\" IS NOT NULL AND \"ReversedAtUtc\" IS NOT NULL))");
                    table.ForeignKey(
                        name: "FK_CustomerReturns_MaterialSales_MaterialSaleId",
                        column: x => x.MaterialSaleId,
                        principalTable: "MaterialSales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerReturns_Parties_CustomerPartyId",
                        column: x => x.CustomerPartyId,
                        principalTable: "Parties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerReturns_Warehouses_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MaterialSaleLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MaterialSaleId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnitOfMeasureId = table.Column<Guid>(type: "uuid", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    UnitCost = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    LineCost = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MaterialSaleLines", x => x.Id);
                    table.CheckConstraint("CK_MaterialSaleLines_CostTogether", "(\"UnitCost\" IS NULL) = (\"LineCost\" IS NULL)");
                    table.CheckConstraint("CK_MaterialSaleLines_LineCost", "\"LineCost\" IS NULL OR \"LineCost\" > 0");
                    table.CheckConstraint("CK_MaterialSaleLines_PositiveQuantity", "\"Quantity\" > 0");
                    table.CheckConstraint("CK_MaterialSaleLines_PositiveUnitPrice", "\"UnitPrice\" > 0");
                    table.CheckConstraint("CK_MaterialSaleLines_UnitCost", "\"UnitCost\" IS NULL OR \"UnitCost\" > 0");
                    table.ForeignKey(
                        name: "FK_MaterialSaleLines_MaterialSales_MaterialSaleId",
                        column: x => x.MaterialSaleId,
                        principalTable: "MaterialSales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MaterialSaleLines_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MaterialSaleLines_UnitsOfMeasure_UnitOfMeasureId",
                        column: x => x.UnitOfMeasureId,
                        principalTable: "UnitsOfMeasure",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CustomerReturnLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerReturnId = table.Column<Guid>(type: "uuid", nullable: false),
                    MaterialSaleLineId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnitOfMeasureId = table.Column<Guid>(type: "uuid", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    UnitCost = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    CreditedAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    CreditedCost = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerReturnLines", x => x.Id);
                    table.CheckConstraint("CK_CustomerReturnLines_CreditedAmount", "\"CreditedAmount\" IS NULL OR \"CreditedAmount\" >= 0");
                    table.CheckConstraint("CK_CustomerReturnLines_CreditedCost", "\"CreditedCost\" IS NULL OR \"CreditedCost\" >= 0");
                    table.CheckConstraint("CK_CustomerReturnLines_CreditedTogether", "(\"CreditedAmount\" IS NULL) = (\"CreditedCost\" IS NULL)");
                    table.CheckConstraint("CK_CustomerReturnLines_PositiveQuantity", "\"Quantity\" > 0");
                    table.CheckConstraint("CK_CustomerReturnLines_PositiveUnitCost", "\"UnitCost\" > 0");
                    table.CheckConstraint("CK_CustomerReturnLines_PositiveUnitPrice", "\"UnitPrice\" > 0");
                    table.ForeignKey(
                        name: "FK_CustomerReturnLines_CustomerReturns_CustomerReturnId",
                        column: x => x.CustomerReturnId,
                        principalTable: "CustomerReturns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CustomerReturnLines_MaterialSaleLines_MaterialSaleLineId",
                        column: x => x.MaterialSaleLineId,
                        principalTable: "MaterialSaleLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerReturnLines_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerReturnLines_UnitsOfMeasure_UnitOfMeasureId",
                        column: x => x.UnitOfMeasureId,
                        principalTable: "UnitsOfMeasure",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FinancialMovements_CustomerReturnId_Kind",
                table: "FinancialMovements",
                columns: new[] { "CustomerReturnId", "Kind" },
                unique: true,
                filter: "\"CustomerReturnId\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_FinancialMovements_CustomerReturn_MatchesKind",
                table: "FinancialMovements",
                sql: "(\"Kind\" IN ('CustomerReturnCredit', 'CustomerReturnCreditReversal'))\n    = (\"CustomerReturnId\" IS NOT NULL)\nAND (\"Kind\" NOT IN ('CustomerReturnCredit', 'CustomerReturnCreditReversal')\n    OR \"CustomerReceivableId\" IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerReceivables_SourceDocumentId",
                table: "CustomerReceivables",
                column: "SourceDocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerReturnLines_MaterialSaleLineId",
                table: "CustomerReturnLines",
                column: "MaterialSaleLineId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerReturnLines_ProductId",
                table: "CustomerReturnLines",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerReturnLines_UnitOfMeasureId",
                table: "CustomerReturnLines",
                column: "UnitOfMeasureId");

            migrationBuilder.CreateIndex(
                name: "UX_CustomerReturnLines_Return_SaleLine",
                table: "CustomerReturnLines",
                columns: new[] { "CustomerReturnId", "MaterialSaleLineId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CustomerReturns_CustomerPartyId",
                table: "CustomerReturns",
                column: "CustomerPartyId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerReturns_MaterialSaleId",
                table: "CustomerReturns",
                column: "MaterialSaleId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerReturns_Status_ReturnDate",
                table: "CustomerReturns",
                columns: new[] { "Status", "ReturnDate" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerReturns_WarehouseId",
                table: "CustomerReturns",
                column: "WarehouseId");

            migrationBuilder.CreateIndex(
                name: "UX_CustomerReturns_ReturnNumber",
                table: "CustomerReturns",
                column: "ReturnNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MaterialSaleLines_MaterialSaleId",
                table: "MaterialSaleLines",
                column: "MaterialSaleId");

            migrationBuilder.CreateIndex(
                name: "IX_MaterialSaleLines_ProductId",
                table: "MaterialSaleLines",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_MaterialSaleLines_UnitOfMeasureId",
                table: "MaterialSaleLines",
                column: "UnitOfMeasureId");

            migrationBuilder.CreateIndex(
                name: "IX_MaterialSales_CustomerPartyId",
                table: "MaterialSales",
                column: "CustomerPartyId");

            migrationBuilder.CreateIndex(
                name: "IX_MaterialSales_FinancialAccountId",
                table: "MaterialSales",
                column: "FinancialAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_MaterialSales_ProjectId",
                table: "MaterialSales",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_MaterialSales_Status_SaleDate",
                table: "MaterialSales",
                columns: new[] { "Status", "SaleDate" });

            migrationBuilder.CreateIndex(
                name: "IX_MaterialSales_WarehouseId",
                table: "MaterialSales",
                column: "WarehouseId");

            migrationBuilder.CreateIndex(
                name: "UX_MaterialSales_CustomerCollectionId",
                table: "MaterialSales",
                column: "CustomerCollectionId",
                unique: true,
                filter: "\"CustomerCollectionId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_MaterialSales_CustomerReceivableId",
                table: "MaterialSales",
                column: "CustomerReceivableId",
                unique: true,
                filter: "\"CustomerReceivableId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_MaterialSales_SaleNumber",
                table: "MaterialSales",
                column: "SaleNumber",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_FinancialMovements_CustomerReturns_CustomerReturnId",
                table: "FinancialMovements",
                column: "CustomerReturnId",
                principalTable: "CustomerReturns",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_FinancialMovements_CustomerReturns_CustomerReturnId",
                table: "FinancialMovements");

            migrationBuilder.DropTable(
                name: "CustomerReturnLines");

            migrationBuilder.DropTable(
                name: "CustomerReturns");

            migrationBuilder.DropTable(
                name: "MaterialSaleLines");

            migrationBuilder.DropTable(
                name: "MaterialSales");

            migrationBuilder.DropIndex(
                name: "IX_FinancialMovements_CustomerReturnId_Kind",
                table: "FinancialMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FinancialMovements_CustomerReturn_MatchesKind",
                table: "FinancialMovements");

            migrationBuilder.DropIndex(
                name: "IX_CustomerReceivables_SourceDocumentId",
                table: "CustomerReceivables");

            migrationBuilder.DropColumn(
                name: "CustomerReturnId",
                table: "FinancialMovements");

            migrationBuilder.DropColumn(
                name: "SourceDocumentId",
                table: "CustomerReceivables");

            migrationBuilder.DropColumn(
                name: "SourceType",
                table: "CustomerReceivables");
        }
    }
}
