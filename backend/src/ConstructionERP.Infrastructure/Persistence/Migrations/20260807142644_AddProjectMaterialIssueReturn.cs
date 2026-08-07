using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConstructionERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddProjectMaterialIssueReturn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_FinancialMovements_PartyId_MatchesPositionType",
                table: "FinancialMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FinancialMovements_PositionType_MatchesKind",
                table: "FinancialMovements");

            migrationBuilder.AddColumn<Guid>(
                name: "ProjectMaterialIssueId",
                table: "FinancialMovements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ProjectMaterialReturnId",
                table: "FinancialMovements",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ProjectMaterialIssues",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    IssueNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    WarehouseId = table.Column<Guid>(type: "uuid", nullable: false),
                    IssueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PostedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReversedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectMaterialIssues", x => x.Id);
                    table.CheckConstraint("CK_ProjectMaterialIssues_StatusTimestamps", "((\"Status\" = 'Draft' AND \"PostedAtUtc\" IS NULL AND \"ReversedAtUtc\" IS NULL) OR (\"Status\" = 'Posted' AND \"PostedAtUtc\" IS NOT NULL AND \"ReversedAtUtc\" IS NULL) OR (\"Status\" = 'Reversed' AND \"PostedAtUtc\" IS NOT NULL AND \"ReversedAtUtc\" IS NOT NULL))");
                    table.ForeignKey(
                        name: "FK_ProjectMaterialIssues_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProjectMaterialIssues_Warehouses_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ProjectMaterialIssueLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectMaterialIssueId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnitOfMeasureId = table.Column<Guid>(type: "uuid", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    UnitCost = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    LineCost = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectMaterialIssueLines", x => x.Id);
                    table.CheckConstraint("CK_ProjectMaterialIssueLines_CostTogether", "(\"UnitCost\" IS NULL) = (\"LineCost\" IS NULL)");
                    table.CheckConstraint("CK_ProjectMaterialIssueLines_LineCost", "\"LineCost\" IS NULL OR \"LineCost\" > 0");
                    table.CheckConstraint("CK_ProjectMaterialIssueLines_PositiveQuantity", "\"Quantity\" > 0");
                    table.CheckConstraint("CK_ProjectMaterialIssueLines_UnitCost", "\"UnitCost\" IS NULL OR \"UnitCost\" > 0");
                    table.ForeignKey(
                        name: "FK_ProjectMaterialIssueLines_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProjectMaterialIssueLines_ProjectMaterialIssues_ProjectMate~",
                        column: x => x.ProjectMaterialIssueId,
                        principalTable: "ProjectMaterialIssues",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProjectMaterialIssueLines_UnitsOfMeasure_UnitOfMeasureId",
                        column: x => x.UnitOfMeasureId,
                        principalTable: "UnitsOfMeasure",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ProjectMaterialReturns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReturnNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ProjectMaterialIssueId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("PK_ProjectMaterialReturns", x => x.Id);
                    table.CheckConstraint("CK_ProjectMaterialReturns_StatusTimestamps", "((\"Status\" = 'Draft' AND \"PostedAtUtc\" IS NULL AND \"ReversedAtUtc\" IS NULL) OR (\"Status\" = 'Posted' AND \"PostedAtUtc\" IS NOT NULL AND \"ReversedAtUtc\" IS NULL) OR (\"Status\" = 'Reversed' AND \"PostedAtUtc\" IS NOT NULL AND \"ReversedAtUtc\" IS NOT NULL))");
                    table.ForeignKey(
                        name: "FK_ProjectMaterialReturns_ProjectMaterialIssues_ProjectMateria~",
                        column: x => x.ProjectMaterialIssueId,
                        principalTable: "ProjectMaterialIssues",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProjectMaterialReturns_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProjectMaterialReturns_Warehouses_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ProjectMaterialReturnLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectMaterialReturnId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectMaterialIssueLineId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnitOfMeasureId = table.Column<Guid>(type: "uuid", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    UnitCost = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    CreditedCost = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectMaterialReturnLines", x => x.Id);
                    table.CheckConstraint("CK_ProjectMaterialReturnLines_CreditedCost", "\"CreditedCost\" IS NULL OR \"CreditedCost\" >= 0");
                    table.CheckConstraint("CK_ProjectMaterialReturnLines_PositiveQuantity", "\"Quantity\" > 0");
                    table.CheckConstraint("CK_ProjectMaterialReturnLines_PositiveUnitCost", "\"UnitCost\" > 0");
                    table.ForeignKey(
                        name: "FK_ProjectMaterialReturnLines_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProjectMaterialReturnLines_ProjectMaterialIssueLines_Projec~",
                        column: x => x.ProjectMaterialIssueLineId,
                        principalTable: "ProjectMaterialIssueLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProjectMaterialReturnLines_ProjectMaterialReturns_ProjectMa~",
                        column: x => x.ProjectMaterialReturnId,
                        principalTable: "ProjectMaterialReturns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProjectMaterialReturnLines_UnitsOfMeasure_UnitOfMeasureId",
                        column: x => x.UnitOfMeasureId,
                        principalTable: "UnitsOfMeasure",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FinancialMovements_ProjectMaterialIssueId_Kind",
                table: "FinancialMovements",
                columns: new[] { "ProjectMaterialIssueId", "Kind" },
                unique: true,
                filter: "\"ProjectMaterialIssueId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialMovements_ProjectMaterialReturnId_Kind",
                table: "FinancialMovements",
                columns: new[] { "ProjectMaterialReturnId", "Kind" },
                unique: true,
                filter: "\"ProjectMaterialReturnId\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_FinancialMovements_PartyId_MatchesPositionType",
                table: "FinancialMovements",
                sql: "(\"PositionType\" IN ('Account', 'ProjectCost')) = (\"PartyId\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_FinancialMovements_PositionType_MatchesKind",
                table: "FinancialMovements",
                sql: "(\"Kind\" IN ('FinancialAccountOpeningBalance',\n            'FinancialAccountOpeningBalanceReversal'))\n    = (\"PositionType\" = 'Account')\nAND (\"Kind\" IN ('ProjectMaterialIssueCost', 'ProjectMaterialIssueCostReversal',\n                'ProjectMaterialReturnCredit',\n                'ProjectMaterialReturnCreditReversal'))\n    = (\"PositionType\" = 'ProjectCost')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_FinancialMovements_ProjectCost_Shape",
                table: "FinancialMovements",
                sql: "\"PositionType\" <> 'ProjectCost'\n    OR (\"FinancialAccountId\" IS NULL AND \"ExpenseId\" IS NULL\n        AND \"ProjectId\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_FinancialMovements_ProjectMaterial_MatchesKind",
                table: "FinancialMovements",
                sql: "(\"Kind\" IN ('ProjectMaterialIssueCost', 'ProjectMaterialIssueCostReversal'))\n    = (\"ProjectMaterialIssueId\" IS NOT NULL)\nAND (\"Kind\" IN ('ProjectMaterialReturnCredit',\n                'ProjectMaterialReturnCreditReversal'))\n    = (\"ProjectMaterialReturnId\" IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMaterialIssueLines_ProductId",
                table: "ProjectMaterialIssueLines",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMaterialIssueLines_ProjectMaterialIssueId",
                table: "ProjectMaterialIssueLines",
                column: "ProjectMaterialIssueId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMaterialIssueLines_UnitOfMeasureId",
                table: "ProjectMaterialIssueLines",
                column: "UnitOfMeasureId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMaterialIssues_ProjectId",
                table: "ProjectMaterialIssues",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMaterialIssues_Status_IssueDate",
                table: "ProjectMaterialIssues",
                columns: new[] { "Status", "IssueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMaterialIssues_WarehouseId",
                table: "ProjectMaterialIssues",
                column: "WarehouseId");

            migrationBuilder.CreateIndex(
                name: "UX_ProjectMaterialIssues_IssueNumber",
                table: "ProjectMaterialIssues",
                column: "IssueNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMaterialReturnLines_ProductId",
                table: "ProjectMaterialReturnLines",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMaterialReturnLines_ProjectMaterialIssueLineId",
                table: "ProjectMaterialReturnLines",
                column: "ProjectMaterialIssueLineId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMaterialReturnLines_UnitOfMeasureId",
                table: "ProjectMaterialReturnLines",
                column: "UnitOfMeasureId");

            migrationBuilder.CreateIndex(
                name: "UX_ProjectMaterialReturnLines_Return_IssueLine",
                table: "ProjectMaterialReturnLines",
                columns: new[] { "ProjectMaterialReturnId", "ProjectMaterialIssueLineId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMaterialReturns_ProjectId",
                table: "ProjectMaterialReturns",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMaterialReturns_ProjectMaterialIssueId",
                table: "ProjectMaterialReturns",
                column: "ProjectMaterialIssueId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMaterialReturns_Status_ReturnDate",
                table: "ProjectMaterialReturns",
                columns: new[] { "Status", "ReturnDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMaterialReturns_WarehouseId",
                table: "ProjectMaterialReturns",
                column: "WarehouseId");

            migrationBuilder.CreateIndex(
                name: "UX_ProjectMaterialReturns_ReturnNumber",
                table: "ProjectMaterialReturns",
                column: "ReturnNumber",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_FinancialMovements_ProjectMaterialIssues_ProjectMaterialIss~",
                table: "FinancialMovements",
                column: "ProjectMaterialIssueId",
                principalTable: "ProjectMaterialIssues",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_FinancialMovements_ProjectMaterialReturns_ProjectMaterialRe~",
                table: "FinancialMovements",
                column: "ProjectMaterialReturnId",
                principalTable: "ProjectMaterialReturns",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_FinancialMovements_ProjectMaterialIssues_ProjectMaterialIss~",
                table: "FinancialMovements");

            migrationBuilder.DropForeignKey(
                name: "FK_FinancialMovements_ProjectMaterialReturns_ProjectMaterialRe~",
                table: "FinancialMovements");

            migrationBuilder.DropTable(
                name: "ProjectMaterialReturnLines");

            migrationBuilder.DropTable(
                name: "ProjectMaterialIssueLines");

            migrationBuilder.DropTable(
                name: "ProjectMaterialReturns");

            migrationBuilder.DropTable(
                name: "ProjectMaterialIssues");

            migrationBuilder.DropIndex(
                name: "IX_FinancialMovements_ProjectMaterialIssueId_Kind",
                table: "FinancialMovements");

            migrationBuilder.DropIndex(
                name: "IX_FinancialMovements_ProjectMaterialReturnId_Kind",
                table: "FinancialMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FinancialMovements_PartyId_MatchesPositionType",
                table: "FinancialMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FinancialMovements_PositionType_MatchesKind",
                table: "FinancialMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FinancialMovements_ProjectCost_Shape",
                table: "FinancialMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FinancialMovements_ProjectMaterial_MatchesKind",
                table: "FinancialMovements");

            migrationBuilder.DropColumn(
                name: "ProjectMaterialIssueId",
                table: "FinancialMovements");

            migrationBuilder.DropColumn(
                name: "ProjectMaterialReturnId",
                table: "FinancialMovements");

            migrationBuilder.AddCheckConstraint(
                name: "CK_FinancialMovements_PartyId_MatchesPositionType",
                table: "FinancialMovements",
                sql: "(\"PositionType\" = 'Account') = (\"PartyId\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_FinancialMovements_PositionType_MatchesKind",
                table: "FinancialMovements",
                sql: "(\"Kind\" IN ('FinancialAccountOpeningBalance',\n            'FinancialAccountOpeningBalanceReversal'))\n    = (\"PositionType\" = 'Account')");
        }
    }
}
