using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConstructionERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStockMovementLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "QuantityScale",
                table: "UnitsOfMeasure",
                type: "integer",
                nullable: true);

            // No stock movement existed before this migration. Backfill the most permissive
            // approved scale so operators can set the correct value before first stock use,
            // then remove nullability without leaving a database default that masks omissions.
            migrationBuilder.Sql("UPDATE \"UnitsOfMeasure\" SET \"QuantityScale\" = 6;");

            migrationBuilder.AlterColumn<int>(
                name: "QuantityScale",
                table: "UnitsOfMeasure",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.CreateTable(
                name: "StockMovements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnitOfMeasureId = table.Column<Guid>(type: "uuid", nullable: false),
                    WarehouseId = table.Column<Guid>(type: "uuid", nullable: false),
                    SignedQuantity = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SourceType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SourceDocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceLineId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceLeg = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DocumentDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PostedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReversalOfStockMovementId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockMovements", x => x.Id);
                    table.CheckConstraint("CK_StockMovements_NonZeroQuantity", "\"SignedQuantity\" <> 0 AND abs(\"SignedQuantity\") <= 999999999999.999999");
                    table.CheckConstraint("CK_StockMovements_NotSelfReversal", "\"ReversalOfStockMovementId\" IS NULL OR \"ReversalOfStockMovementId\" <> \"Id\"");
                    table.CheckConstraint("CK_StockMovements_ReversalShape", "((\"Kind\" = 'Reversal' AND \"ReversalOfStockMovementId\" IS NOT NULL) OR (\"Kind\" <> 'Reversal' AND \"ReversalOfStockMovementId\" IS NULL))");
                    table.ForeignKey(
                        name: "FK_StockMovements_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockMovements_StockMovements_ReversalOfStockMovementId",
                        column: x => x.ReversalOfStockMovementId,
                        principalTable: "StockMovements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockMovements_UnitsOfMeasure_UnitOfMeasureId",
                        column: x => x.UnitOfMeasureId,
                        principalTable: "UnitsOfMeasure",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockMovements_Warehouses_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_UnitsOfMeasure_QuantityScale",
                table: "UnitsOfMeasure",
                sql: "\"QuantityScale\" BETWEEN 0 AND 6");

            migrationBuilder.CreateIndex(
                name: "IX_StockMovements_Product_Warehouse_PostedAtUtc",
                table: "StockMovements",
                columns: new[] { "ProductId", "WarehouseId", "PostedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_StockMovements_UnitOfMeasureId",
                table: "StockMovements",
                column: "UnitOfMeasureId");

            migrationBuilder.CreateIndex(
                name: "IX_StockMovements_WarehouseId",
                table: "StockMovements",
                column: "WarehouseId");

            migrationBuilder.CreateIndex(
                name: "UX_StockMovements_ReversalOfStockMovementId",
                table: "StockMovements",
                column: "ReversalOfStockMovementId",
                unique: true,
                filter: "\"ReversalOfStockMovementId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_StockMovements_Source",
                table: "StockMovements",
                columns: new[] { "SourceType", "SourceDocumentId", "SourceLineId", "SourceLeg" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StockMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_UnitsOfMeasure_QuantityScale",
                table: "UnitsOfMeasure");

            migrationBuilder.DropColumn(
                name: "QuantityScale",
                table: "UnitsOfMeasure");
        }
    }
}
