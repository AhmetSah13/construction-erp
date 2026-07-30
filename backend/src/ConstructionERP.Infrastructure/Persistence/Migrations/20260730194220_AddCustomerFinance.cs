using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConstructionERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerFinance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "ExpenseId",
                table: "FinancialMovements",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "CustomerCollectionId",
                table: "FinancialMovements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CustomerReceivableId",
                table: "FinancialMovements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PositionType",
                table: "FinancialMovements",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.Sql(
                """UPDATE "FinancialMovements" SET "PositionType" = 'Payable' WHERE "PositionType" IS NULL""");

            migrationBuilder.AlterColumn<string>(
                name: "PositionType",
                table: "FinancialMovements",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32,
                oldNullable: true);

            migrationBuilder.CreateTable(
                name: "CustomerReceivables",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReceivableNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    CustomerPartyId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReceivableDate = table.Column<DateOnly>(type: "date", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ReversalOfReceivableId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PostedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReversedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerReceivables", x => x.Id);
                    table.CheckConstraint("CK_CustomerReceivables_Amount_Positive", "\"Amount\" > 0");
                    table.ForeignKey(
                        name: "FK_CustomerReceivables_CustomerReceivables_ReversalOfReceivabl~",
                        column: x => x.ReversalOfReceivableId,
                        principalTable: "CustomerReceivables",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerReceivables_Parties_CustomerPartyId",
                        column: x => x.CustomerPartyId,
                        principalTable: "Parties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerReceivables_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CustomerCollections",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CollectionNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    CustomerReceivableId = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerPartyId = table.Column<Guid>(type: "uuid", nullable: false),
                    FinancialAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    CollectionDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ReversalOfCollectionId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PostedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReversedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerCollections", x => x.Id);
                    table.CheckConstraint("CK_CustomerCollections_Amount_Positive", "\"Amount\" > 0");
                    table.ForeignKey(
                        name: "FK_CustomerCollections_CustomerCollections_ReversalOfCollectio~",
                        column: x => x.ReversalOfCollectionId,
                        principalTable: "CustomerCollections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerCollections_CustomerReceivables_CustomerReceivableId",
                        column: x => x.CustomerReceivableId,
                        principalTable: "CustomerReceivables",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerCollections_FinancialAccounts_FinancialAccountId",
                        column: x => x.FinancialAccountId,
                        principalTable: "FinancialAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerCollections_Parties_CustomerPartyId",
                        column: x => x.CustomerPartyId,
                        principalTable: "Parties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FinancialMovements_CustomerCollectionId_Kind",
                table: "FinancialMovements",
                columns: new[] { "CustomerCollectionId", "Kind" },
                unique: true,
                filter: "\"CustomerCollectionId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialMovements_CustomerReceivableId_Kind_ReceivableEffects",
                table: "FinancialMovements",
                columns: new[] { "CustomerReceivableId", "Kind" },
                unique: true,
                filter: "\"CustomerReceivableId\" IS NOT NULL AND \"Kind\" IN ('CustomerReceivable', 'CustomerReceivableReversal')");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerCollections_CollectionNumber",
                table: "CustomerCollections",
                column: "CollectionNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CustomerCollections_CustomerPartyId",
                table: "CustomerCollections",
                column: "CustomerPartyId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerCollections_CustomerReceivableId",
                table: "CustomerCollections",
                column: "CustomerReceivableId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerCollections_FinancialAccountId",
                table: "CustomerCollections",
                column: "FinancialAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerCollections_ReversalOfCollectionId",
                table: "CustomerCollections",
                column: "ReversalOfCollectionId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerCollections_Status_CollectionDate",
                table: "CustomerCollections",
                columns: new[] { "Status", "CollectionDate" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerReceivables_CustomerPartyId",
                table: "CustomerReceivables",
                column: "CustomerPartyId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerReceivables_DueDate",
                table: "CustomerReceivables",
                column: "DueDate");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerReceivables_ProjectId",
                table: "CustomerReceivables",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerReceivables_ReceivableNumber",
                table: "CustomerReceivables",
                column: "ReceivableNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CustomerReceivables_ReversalOfReceivableId",
                table: "CustomerReceivables",
                column: "ReversalOfReceivableId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerReceivables_Status_ReceivableDate",
                table: "CustomerReceivables",
                columns: new[] { "Status", "ReceivableDate" });

            migrationBuilder.AddForeignKey(
                name: "FK_FinancialMovements_CustomerCollections_CustomerCollectionId",
                table: "FinancialMovements",
                column: "CustomerCollectionId",
                principalTable: "CustomerCollections",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_FinancialMovements_CustomerReceivables_CustomerReceivableId",
                table: "FinancialMovements",
                column: "CustomerReceivableId",
                principalTable: "CustomerReceivables",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_FinancialMovements_CustomerCollections_CustomerCollectionId",
                table: "FinancialMovements");

            migrationBuilder.DropForeignKey(
                name: "FK_FinancialMovements_CustomerReceivables_CustomerReceivableId",
                table: "FinancialMovements");

            migrationBuilder.DropTable(
                name: "CustomerCollections");

            migrationBuilder.DropTable(
                name: "CustomerReceivables");

            migrationBuilder.DropIndex(
                name: "IX_FinancialMovements_CustomerCollectionId_Kind",
                table: "FinancialMovements");

            migrationBuilder.DropIndex(
                name: "IX_FinancialMovements_CustomerReceivableId_Kind_ReceivableEffects",
                table: "FinancialMovements");

            migrationBuilder.DropColumn(
                name: "CustomerCollectionId",
                table: "FinancialMovements");

            migrationBuilder.DropColumn(
                name: "CustomerReceivableId",
                table: "FinancialMovements");

            migrationBuilder.DropColumn(
                name: "PositionType",
                table: "FinancialMovements");

            migrationBuilder.AlterColumn<Guid>(
                name: "ExpenseId",
                table: "FinancialMovements",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
