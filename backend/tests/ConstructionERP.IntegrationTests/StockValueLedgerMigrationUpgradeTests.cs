using ConstructionERP.Domain.Inventory;
using ConstructionERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace ConstructionERP.IntegrationTests;

/// <summary>
/// Proves that a database already holding stock upgrades through <c>AddStockValueLedger</c>
/// without a reset and without acquiring a single invented cost.
/// </summary>
/// <remarks>
/// This is the migration half of the INV-06A promise: legacy quantity keeps a null
/// <c>UnitCost</c> permanently, no <c>StockCostEntry</c> appears from nowhere, and deployment
/// alone does not activate valuation — only an operator posting a <c>StockValuationOpening</c>
/// does. Uses its own throwaway PostgreSQL container so it does not depend on the shared
/// already-at-latest <see cref="Infrastructure.PostgresDatabaseFixture"/>.
/// </remarks>
public sealed class StockValueLedgerMigrationUpgradeTests
{
    private const string BeforeStockValueLedger = "20260802180809_AddSupplierReturnLineCreditedAmount";

    [Fact]
    public async Task ExistingStock_SurvivesTheValueLedgerUpgrade_WithNoCostInvented()
    {
        await using var container = new PostgreSqlBuilder("postgres:18-alpine")
            .WithDatabase("construction_erp_value_upgrade")
            .WithUsername("construction_erp_value_upgrade")
            .WithPassword("construction_erp_value_upgrade")
            .Build();

        await container.StartAsync(TestContext.Current.CancellationToken);

        var options = new DbContextOptionsBuilder<ConstructionErpDbContext>()
            .UseNpgsql(container.GetConnectionString())
            .Options;

        var unitId = Guid.CreateVersion7();
        var productId = Guid.CreateVersion7();
        var warehouseId = Guid.CreateVersion7();
        var documentId = Guid.CreateVersion7();
        var lineId = Guid.CreateVersion7();
        var movementId = Guid.CreateVersion7();
        var now = new DateTime(2026, 8, 6, 12, 0, 0, DateTimeKind.Utc);
        var documentDate = new DateOnly(2026, 8, 6);

        await using (var dbContext = new ConstructionErpDbContext(options))
        {
            await dbContext.Database.MigrateAsync(
                BeforeStockValueLedger, TestContext.Current.CancellationToken);

            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO "UnitsOfMeasure"
                     ("Id", "Code", "NormalizedCode", "Name", "QuantityScale", "IsArchived",
                      "CreatedAtUtc", "UpdatedAtUtc")
                 VALUES ({unitId}, {"U-LEGACY"}, {"U-LEGACY"}, {"Legacy unit"}, 6, false, {now}, {now});
                 """,
                TestContext.Current.CancellationToken);

            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO "Products"
                     ("Id", "Code", "NormalizedCode", "Name", "BaseUnitOfMeasureId", "Barcode",
                      "IsArchived", "CreatedAtUtc", "UpdatedAtUtc")
                 VALUES ({productId}, {"P-LEGACY"}, {"P-LEGACY"}, {"Legacy product"}, {unitId},
                         NULL, false, {now}, {now});
                 """,
                TestContext.Current.CancellationToken);

            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO "Warehouses"
                     ("Id", "Code", "NormalizedCode", "Name", "IsArchived", "CreatedAtUtc",
                      "UpdatedAtUtc")
                 VALUES ({warehouseId}, {"W-LEGACY"}, {"W-LEGACY"}, {"Legacy warehouse"}, false,
                         {now}, {now});
                 """,
                TestContext.Current.CancellationToken);

            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO "StockDocuments"
                     ("Id", "DocumentNumber", "Type", "DocumentDate", "ReasonCode", "Note",
                      "Status", "CreatedAtUtc", "UpdatedAtUtc", "PostedAtUtc", "ReversedAtUtc")
                 VALUES ({documentId}, {"OPN-LEGACY-1"}, {"OpeningStock"}, {documentDate},
                         {"OpeningBalance"}, {"Legacy opening stock"}, {"Posted"}, {now}, {now},
                         {now}, NULL);
                 """,
                TestContext.Current.CancellationToken);

            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO "StockDocumentLines"
                     ("Id", "StockDocumentId", "ProductId", "WarehouseId", "Quantity", "Direction")
                 VALUES ({lineId}, {documentId}, {productId}, {warehouseId}, {12.5m}, {"In"});
                 """,
                TestContext.Current.CancellationToken);

            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO "StockMovements"
                     ("Id", "ProductId", "UnitOfMeasureId", "WarehouseId", "SignedQuantity",
                      "Kind", "SourceType", "SourceDocumentId", "SourceLineId", "SourceLeg",
                      "DocumentDate", "PostedAtUtc", "CreatedAtUtc", "ReversalOfStockMovementId")
                 VALUES ({movementId}, {productId}, {unitId}, {warehouseId}, {12.5m},
                         {"OpeningStock"}, {"OpeningStock"}, {documentId}, {lineId}, {"Primary"},
                         {documentDate}, {now}, {now}, NULL);
                 """,
                TestContext.Current.CancellationToken);
        }

        await using (var dbContext = new ConstructionErpDbContext(options))
        {
            await dbContext.Database.MigrateAsync(
                cancellationToken: TestContext.Current.CancellationToken);

            var document = await dbContext.StockDocuments.AsNoTracking()
                .Include(item => item.Lines)
                .SingleAsync(item => item.Id == documentId, TestContext.Current.CancellationToken);
            var line = Assert.Single(document.Lines);

            // The legacy line keeps a null cost. Nullability in the database is exactly what makes
            // that legal; the requirement for new documents is an application rule, because the
            // column could not be made non-null without fabricating history.
            Assert.Null(line.UnitCost);
            Assert.Equal(12.5m, line.Quantity);
            Assert.Equal(StockDocumentStatus.Posted, document.Status);

            Assert.Equal(
                12.5m,
                await dbContext.StockMovements.AsNoTracking()
                    .SumAsync(movement => movement.SignedQuantity,
                        TestContext.Current.CancellationToken));

            // No value appeared from anywhere, and deployment did not activate valuation.
            Assert.Equal(
                0,
                await dbContext.StockCostEntries.CountAsync(
                    TestContext.Current.CancellationToken));
            Assert.Equal(
                0,
                await dbContext.StockValuationOpenings.CountAsync(
                    TestContext.Current.CancellationToken));
        }
    }
}
