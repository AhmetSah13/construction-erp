using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConstructionERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFinancialOpeningEntries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "PartyId",
                table: "FinancialMovements",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "FinancialOpeningEntryId",
                table: "FinancialMovements",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FinancialOpeningEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OpeningNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    PartyId = table.Column<Guid>(type: "uuid", nullable: true),
                    FinancialAccountId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    OpeningDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ReversalOfOpeningEntryId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PostedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReversedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinancialOpeningEntries", x => x.Id);
                    table.CheckConstraint("CK_FinancialOpeningEntries_Amount_NonZeroForAccountOpenings", "\"Type\" <> 'FinancialAccountBalance' OR \"Amount\" <> 0");
                    table.CheckConstraint("CK_FinancialOpeningEntries_Amount_PositiveForPartyOpenings", "\"Type\" NOT IN ('SupplierPayable', 'CustomerReceivable') OR \"Amount\" > 0");
                    table.CheckConstraint("CK_FinancialOpeningEntries_TargetMatchesType", "(\"Type\" IN ('SupplierPayable', 'CustomerReceivable')\n    AND \"PartyId\" IS NOT NULL AND \"FinancialAccountId\" IS NULL)\nOR (\"Type\" = 'FinancialAccountBalance'\n    AND \"FinancialAccountId\" IS NOT NULL AND \"PartyId\" IS NULL\n    AND \"ProjectId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_FinancialOpeningEntries_FinancialAccounts_FinancialAccountId",
                        column: x => x.FinancialAccountId,
                        principalTable: "FinancialAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancialOpeningEntries_FinancialOpeningEntries_ReversalOfO~",
                        column: x => x.ReversalOfOpeningEntryId,
                        principalTable: "FinancialOpeningEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancialOpeningEntries_Parties_PartyId",
                        column: x => x.PartyId,
                        principalTable: "Parties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancialOpeningEntries_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FinancialMovements_FinancialOpeningEntryId",
                table: "FinancialMovements",
                column: "FinancialOpeningEntryId",
                unique: true,
                filter: "\"FinancialOpeningEntryId\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_FinancialMovements_AccountPosition_RequiresAccount",
                table: "FinancialMovements",
                sql: "\"PositionType\" <> 'Account' OR \"FinancialAccountId\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_FinancialMovements_OpeningEntry_MatchesKind",
                table: "FinancialMovements",
                sql: "(\"Kind\" IN ('SupplierOpeningPayable', 'SupplierOpeningPayableReversal',\n            'CustomerOpeningReceivable', 'CustomerOpeningReceivableReversal',\n            'FinancialAccountOpeningBalance',\n            'FinancialAccountOpeningBalanceReversal'))\n    = (\"FinancialOpeningEntryId\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_FinancialMovements_PartyId_MatchesPositionType",
                table: "FinancialMovements",
                sql: "(\"PositionType\" = 'Account') = (\"PartyId\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_FinancialMovements_PositionType_MatchesKind",
                table: "FinancialMovements",
                sql: "(\"Kind\" IN ('FinancialAccountOpeningBalance',\n            'FinancialAccountOpeningBalanceReversal'))\n    = (\"PositionType\" = 'Account')");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialOpeningEntries_ActiveAccountOpening",
                table: "FinancialOpeningEntries",
                columns: new[] { "FinancialAccountId", "Currency" },
                unique: true,
                filter: "\"Type\" = 'FinancialAccountBalance' AND \"Status\" = 'Posted' AND \"ReversalOfOpeningEntryId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialOpeningEntries_FinancialAccountId_OpeningDate",
                table: "FinancialOpeningEntries",
                columns: new[] { "FinancialAccountId", "OpeningDate" });

            migrationBuilder.CreateIndex(
                name: "IX_FinancialOpeningEntries_OpeningNumber",
                table: "FinancialOpeningEntries",
                column: "OpeningNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinancialOpeningEntries_PartyId_OpeningDate",
                table: "FinancialOpeningEntries",
                columns: new[] { "PartyId", "OpeningDate" });

            migrationBuilder.CreateIndex(
                name: "IX_FinancialOpeningEntries_ProjectId",
                table: "FinancialOpeningEntries",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialOpeningEntries_ReversalOfOpeningEntryId",
                table: "FinancialOpeningEntries",
                column: "ReversalOfOpeningEntryId",
                unique: true,
                filter: "\"ReversalOfOpeningEntryId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialOpeningEntries_Type_Status_OpeningDate",
                table: "FinancialOpeningEntries",
                columns: new[] { "Type", "Status", "OpeningDate" });

            migrationBuilder.AddForeignKey(
                name: "FK_FinancialMovements_FinancialOpeningEntries_FinancialOpening~",
                table: "FinancialMovements",
                column: "FinancialOpeningEntryId",
                principalTable: "FinancialOpeningEntries",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_FinancialMovements_FinancialOpeningEntries_FinancialOpening~",
                table: "FinancialMovements");

            migrationBuilder.DropTable(
                name: "FinancialOpeningEntries");

            migrationBuilder.DropIndex(
                name: "IX_FinancialMovements_FinancialOpeningEntryId",
                table: "FinancialMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FinancialMovements_AccountPosition_RequiresAccount",
                table: "FinancialMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FinancialMovements_OpeningEntry_MatchesKind",
                table: "FinancialMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FinancialMovements_PartyId_MatchesPositionType",
                table: "FinancialMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FinancialMovements_PositionType_MatchesKind",
                table: "FinancialMovements");

            migrationBuilder.DropColumn(
                name: "FinancialOpeningEntryId",
                table: "FinancialMovements");

            migrationBuilder.AlterColumn<Guid>(
                name: "PartyId",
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
