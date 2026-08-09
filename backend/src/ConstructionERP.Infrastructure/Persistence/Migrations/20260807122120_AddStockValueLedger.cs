using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConstructionERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStockValueLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "UnitCost",
                table: "StockDocumentLines",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "StockValuationOpenings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DocumentNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    DocumentDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PostedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReversedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockValuationOpenings", x => x.Id);
                    table.CheckConstraint("CK_StockValuationOpenings_Currency", "\"Currency\" = 'TRY'");
                    table.CheckConstraint("CK_StockValuationOpenings_StatusTimestamps", "((\"Status\" = 'Draft' AND \"PostedAtUtc\" IS NULL AND \"ReversedAtUtc\" IS NULL) OR (\"Status\" = 'Posted' AND \"PostedAtUtc\" IS NOT NULL AND \"ReversedAtUtc\" IS NULL) OR (\"Status\" = 'Reversed' AND \"PostedAtUtc\" IS NOT NULL AND \"ReversedAtUtc\" IS NOT NULL))");
                });

            migrationBuilder.CreateTable(
                name: "StockCostEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StockMovementId = table.Column<Guid>(type: "uuid", nullable: true),
                    StockValuationOpeningId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    WarehouseId = table.Column<Guid>(type: "uuid", nullable: false),
                    SignedQuantity = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    SignedCostValue = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Source = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ReversalOfStockCostEntryId = table.Column<Guid>(type: "uuid", nullable: true),
                    ValuedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockCostEntries", x => x.Id);
                    table.CheckConstraint("CK_StockCostEntries_Currency", "\"Currency\" = 'TRY'");
                    table.CheckConstraint("CK_StockCostEntries_NonZeroQuantity", "\"SignedQuantity\" <> 0 AND abs(\"SignedQuantity\") <= 999999999999.999999");
                    table.CheckConstraint("CK_StockCostEntries_NotSelfReversal", "\"ReversalOfStockCostEntryId\" IS NULL OR \"ReversalOfStockCostEntryId\" <> \"Id\"");
                    table.CheckConstraint("CK_StockCostEntries_ReversalShape", "(\"Source\" IN ('Reversal', 'OpeningValuationReversal')\n  AND \"ReversalOfStockCostEntryId\" IS NOT NULL)\nOR (\"Source\" NOT IN ('Reversal', 'OpeningValuationReversal')\n  AND \"ReversalOfStockCostEntryId\" IS NULL)");
                    table.CheckConstraint("CK_StockCostEntries_SourceShape", "(\"Source\" IN ('OpeningValuation', 'OpeningValuationReversal')\n  AND \"StockMovementId\" IS NULL AND \"StockValuationOpeningId\" IS NOT NULL)\nOR (\"Source\" NOT IN ('OpeningValuation', 'OpeningValuationReversal')\n  AND \"StockMovementId\" IS NOT NULL AND \"StockValuationOpeningId\" IS NULL)");
                    table.CheckConstraint("CK_StockCostEntries_ValueSign", "\"SignedCostValue\" = 0 OR sign(\"SignedQuantity\") = sign(\"SignedCostValue\")");
                    table.ForeignKey(
                        name: "FK_StockCostEntries_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockCostEntries_StockCostEntries_ReversalOfStockCostEntryId",
                        column: x => x.ReversalOfStockCostEntryId,
                        principalTable: "StockCostEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockCostEntries_StockMovements_StockMovementId",
                        column: x => x.StockMovementId,
                        principalTable: "StockMovements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockCostEntries_StockValuationOpenings_StockValuationOpeni~",
                        column: x => x.StockValuationOpeningId,
                        principalTable: "StockValuationOpenings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockCostEntries_Warehouses_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StockValuationOpeningLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StockValuationOpeningId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    WarehouseId = table.Column<Guid>(type: "uuid", nullable: false),
                    OpeningUnitCost = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    ValuedQuantity = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    Value = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockValuationOpeningLines", x => x.Id);
                    table.CheckConstraint("CK_StockValuationOpeningLines_PositiveUnitCost", "\"OpeningUnitCost\" > 0");
                    table.CheckConstraint("CK_StockValuationOpeningLines_Valuation", "(\"ValuedQuantity\" IS NULL AND \"Value\" IS NULL)\nOR (\"ValuedQuantity\" > 0 AND \"Value\" > 0)");
                    table.ForeignKey(
                        name: "FK_StockValuationOpeningLines_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockValuationOpeningLines_StockValuationOpenings_StockValu~",
                        column: x => x.StockValuationOpeningId,
                        principalTable: "StockValuationOpenings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_StockValuationOpeningLines_Warehouses_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockDocumentLines_UnitCost",
                table: "StockDocumentLines",
                sql: "\"UnitCost\" IS NULL OR (\"UnitCost\" > 0 AND \"Direction\" = 'In')");

            migrationBuilder.CreateIndex(
                name: "IX_StockCostEntries_Product_Warehouse_ValuedAtUtc",
                table: "StockCostEntries",
                columns: new[] { "ProductId", "WarehouseId", "ValuedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_StockCostEntries_WarehouseId",
                table: "StockCostEntries",
                column: "WarehouseId");

            migrationBuilder.CreateIndex(
                name: "UX_StockCostEntries_Opening_Product_Warehouse",
                table: "StockCostEntries",
                columns: new[] { "StockValuationOpeningId", "ProductId", "WarehouseId" },
                unique: true,
                filter: "\"StockValuationOpeningId\" IS NOT NULL AND \"ReversalOfStockCostEntryId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_StockCostEntries_ReversalOfStockCostEntryId",
                table: "StockCostEntries",
                column: "ReversalOfStockCostEntryId",
                unique: true,
                filter: "\"ReversalOfStockCostEntryId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_StockCostEntries_StockMovementId",
                table: "StockCostEntries",
                column: "StockMovementId",
                unique: true,
                filter: "\"StockMovementId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_StockValuationOpeningLines_ProductId",
                table: "StockValuationOpeningLines",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_StockValuationOpeningLines_WarehouseId",
                table: "StockValuationOpeningLines",
                column: "WarehouseId");

            migrationBuilder.CreateIndex(
                name: "UX_StockValuationOpeningLines_Document_Product_Warehouse",
                table: "StockValuationOpeningLines",
                columns: new[] { "StockValuationOpeningId", "ProductId", "WarehouseId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StockValuationOpenings_Status",
                table: "StockValuationOpenings",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "UX_StockValuationOpenings_DocumentNumber",
                table: "StockValuationOpenings",
                column: "DocumentNumber",
                unique: true);

            // Invariant I9: at most one ACTIVE Posted valuation opening may exist. A unique index
            // over a constant expression, filtered to Posted rows, permits exactly one such row
            // for the whole table. Reversed openings stay as history and do not block a
            // replacement. Written as raw SQL because a constant-expression index has no
            // fluent-API equivalent; it is the final barrier behind the lifecycle check, so two
            // concurrent posts cannot both activate valuation.
            migrationBuilder.Sql(
                """
                CREATE UNIQUE INDEX "UX_StockValuationOpenings_ActivePosted"
                    ON "StockValuationOpenings" ((1))
                    WHERE "Status" = 'Posted';
                """);

            // This migration adds no data. Existing StockDocumentLines keep a null UnitCost
            // permanently and no historical cost is invented anywhere: deployment does not
            // activate valuation, and until an operator posts a StockValuationOpening the system
            // runs exactly as it did before (ADR-011 INV-06 section 13).
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """DROP INDEX IF EXISTS "UX_StockValuationOpenings_ActivePosted";""");

            migrationBuilder.DropTable(
                name: "StockCostEntries");

            migrationBuilder.DropTable(
                name: "StockValuationOpeningLines");

            migrationBuilder.DropTable(
                name: "StockValuationOpenings");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StockDocumentLines_UnitCost",
                table: "StockDocumentLines");

            migrationBuilder.DropColumn(
                name: "UnitCost",
                table: "StockDocumentLines");
        }
    }
}
