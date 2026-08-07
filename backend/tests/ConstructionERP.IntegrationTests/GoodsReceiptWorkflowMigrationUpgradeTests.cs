using ConstructionERP.Domain.Finance;
using ConstructionERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

namespace ConstructionERP.IntegrationTests;

/// <summary>
/// Proves that databases with pre-goods-receipt Expenses upgrade through
/// <c>AddGoodsReceiptWorkflow</c> without data loss or a weakened source-identity rule.
/// </summary>
/// <remarks>
/// Uses its own throwaway PostgreSQL container so it does not depend on the shared
/// already-at-latest <see cref="Infrastructure.PostgresDatabaseFixture"/>.
/// </remarks>
public sealed class GoodsReceiptWorkflowMigrationUpgradeTests
{
    private const string BeforeGoodsReceiptWorkflow = "20260802150953_AddPurchasingDocuments";

    [Fact]
    public async Task LegacyManualExpenses_SurviveGoodsReceiptWorkflowUpgrade_WithSourceIdentityEnforced()
    {
        await using var container = new PostgreSqlBuilder("postgres:18-alpine")
            .WithDatabase("construction_erp_migration_upgrade")
            .WithUsername("construction_erp_migration_upgrade")
            .WithPassword("construction_erp_migration_upgrade")
            .Build();

        await container.StartAsync(TestContext.Current.CancellationToken);

        var options = new DbContextOptionsBuilder<ConstructionErpDbContext>()
            .UseNpgsql(container.GetConnectionString())
            .Options;

        var expenseId = Guid.CreateVersion7();
        var supplierId = Guid.CreateVersion7();
        var now = new DateTime(2026, 8, 1, 12, 0, 0, DateTimeKind.Utc);

        await using (var dbContext = new ConstructionErpDbContext(options))
        {
            await dbContext.Database.MigrateAsync(
                BeforeGoodsReceiptWorkflow,
                TestContext.Current.CancellationToken);

            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO "Parties"
                     ("Id", "DisplayName", "Kind", "TaxNumber", "TaxOffice", "Email", "Phone",
                      "Address", "IsArchived", "CreatedAtUtc", "UpdatedAtUtc")
                 VALUES
                     ({supplierId}, {"Legacy Supplier"}, {"Organization"}, NULL, NULL, NULL, NULL,
                      NULL, false, {now}, {now});
                 """,
                TestContext.Current.CancellationToken);

            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO "PartyRoles" ("PartyId", "Role")
                 VALUES ({supplierId}, {"Supplier"});
                 """,
                TestContext.Current.CancellationToken);

            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO "Expenses"
                     ("Id", "ExpenseNumber", "SupplierPartyId", "ProjectId", "ExpenseDate",
                      "Description", "Amount", "Currency", "Status", "ReversalOfExpenseId",
                      "CreatedAtUtc", "UpdatedAtUtc", "PostedAtUtc", "ReversedAtUtc")
                 VALUES
                     ({expenseId}, {"EXP-LEGACY-1"}, {supplierId}, NULL, DATE '2026-08-01',
                      {"Pre-receipt manual expense"}, {1250.50m}, {"TRY"}, {"Draft"}, NULL,
                      {now}, {now}, NULL, NULL);
                 """,
                TestContext.Current.CancellationToken);
        }

        await using (var dbContext = new ConstructionErpDbContext(options))
        {
            await dbContext.Database.MigrateAsync(cancellationToken: TestContext.Current.CancellationToken);

            var expense = await dbContext.Expenses.SingleAsync(
                candidate => candidate.Id == expenseId,
                TestContext.Current.CancellationToken);

            Assert.Equal(ExpenseSourceType.Manual, expense.SourceType);
            Assert.Null(expense.SourceDocumentId);
            Assert.Equal("EXP-LEGACY-1", expense.ExpenseNumber);
            Assert.Equal(1_250.50m, expense.Amount);
            Assert.Equal(ExpenseStatus.Draft, expense.Status);

            var exception = await Assert.ThrowsAsync<PostgresException>(() =>
                dbContext.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                     UPDATE "Expenses"
                     SET "SourceType" = {"PurchaseReceipt"}, "SourceDocumentId" = NULL
                     WHERE "Id" = {expenseId};
                     """,
                    TestContext.Current.CancellationToken));

            Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
            Assert.Contains(
                "CK_Expenses_SourceIdentity",
                exception.Message,
                StringComparison.Ordinal);
        }
    }
}
