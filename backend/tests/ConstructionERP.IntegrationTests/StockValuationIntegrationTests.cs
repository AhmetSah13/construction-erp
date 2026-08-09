using System.Net;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Application.Parties;
using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Inventory;
using ConstructionERP.Domain.Parties;
using ConstructionERP.Infrastructure.Persistence;
using ConstructionERP.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ConstructionERP.IntegrationTests;

/// <summary>
/// INV-06A: the stock value ledger and the valuation cutover, against real PostgreSQL.
/// </summary>
/// <remarks>
/// The whole point of this phase is a boundary: before the cutover, movements carry no cost and
/// that is permanent; after it, every movement carries exactly one. These tests exercise both
/// sides, the race between them, and the residual rules that keep on-hand value non-negative and
/// exactly zero whenever quantity is.
/// </remarks>
[Collection(ApiCollectionDefinition.Name)]
public sealed class StockValuationIntegrationTests(PostgresDatabaseFixture database) : IAsyncLifetime
{
    private static readonly DateTime UtcNow = new(2026, 8, 7, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly OperationDate = new(2026, 8, 7);

    public async ValueTask InitializeAsync() => await database.ResetApplicationDataAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task BeforeCutover_MovementsPostWithNoCostEntryAndStatusReportsUnvalued()
    {
        var masters = await CreateMastersAsync("PRE");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        await PostOpeningStockAsync(client, masters, 10m, unitCost: 25m);

        await using var db = CreateDbContext();
        Assert.Equal(
            1, await db.StockMovements.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(
            0, await db.StockCostEntries.CountAsync(TestContext.Current.CancellationToken));

        var status = await GetAsync<StockValuationStatusResponse>(
            client, "/api/inventory/stock-valuation-openings/status");
        Assert.False(status.IsActivated);
        Assert.Null(status.CutoverAtUtc);

        var value = Assert.Single(await GetAsync<List<StockValueResponse>>(
            client, "/api/inventory/stock/value"));
        Assert.Equal(10m, value.OnHandQuantity);
        Assert.Equal(0m, value.OnHandValue);
        Assert.Equal(0m, value.AverageUnitCost);
    }

    [Fact]
    public async Task PostingAnOpening_IsRefusedUnlessItCoversExactlyThePairsHoldingStock()
    {
        var covered = await CreateMastersAsync("COVER-A");
        var missing = await CreateMastersAsync("COVER-B");
        var empty = await CreateMastersAsync("COVER-C");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        await PostOpeningStockAsync(client, covered, 10m, 25m);
        await PostOpeningStockAsync(client, missing, 4m, 5m);

        var incomplete = await CreateValuationOpeningAsync(client, (covered, 25m));
        using var incompleteResponse = await client.PostEmptyAsync(
            $"/api/inventory/stock-valuation-openings/{incomplete.Id}/post");
        Assert.Equal(HttpStatusCode.Conflict, incompleteResponse.StatusCode);
        Assert.Equal(
            InventoryErrorCodes.ValuationCoverageIncomplete,
            (await incompleteResponse.ReadProblemAsync()).Code);

        var invalid = await CreateValuationOpeningAsync(
            client, (covered, 25m), (missing, 5m), (empty, 1m));
        using var invalidResponse = await client.PostEmptyAsync(
            $"/api/inventory/stock-valuation-openings/{invalid.Id}/post");
        Assert.Equal(HttpStatusCode.Conflict, invalidResponse.StatusCode);
        Assert.Equal(
            InventoryErrorCodes.ValuationCoverageInvalid,
            (await invalidResponse.ReadProblemAsync()).Code);

        await using var db = CreateDbContext();
        Assert.Equal(
            0, await db.StockCostEntries.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(
            0,
            await db.StockValuationOpenings
                .CountAsync(item => item.Status == StockDocumentStatus.Posted,
                    TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Cutover_ValuesEveryPairOnceAndBecomesTheDerivedCutoverInstant()
    {
        var first = await CreateMastersAsync("CUT-A");
        var second = await CreateMastersAsync("CUT-B");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        await PostOpeningStockAsync(client, first, 10m, 25m);
        await PostOpeningStockAsync(client, second, 3.5m, 4m);

        // 3.5 * 12.345 = 43.2075, which rounds away from zero to 43.21.
        var posted = await PostValuationOpeningAsync(client, (first, 25m), (second, 12.345m));

        Assert.Equal(StockDocumentStatus.Posted, posted.Status);
        Assert.Equal(250m + 43.21m, posted.TotalValue);
        Assert.All(posted.Lines, line => Assert.NotNull(line.ValuedQuantity));

        var status = await GetAsync<StockValuationStatusResponse>(
            client, "/api/inventory/stock-valuation-openings/status");
        Assert.True(status.IsActivated);
        Assert.Equal(posted.Id, status.ActiveOpeningId);
        Assert.Equal(posted.PostedAtUtc, status.CutoverAtUtc);

        await using var db = CreateDbContext();
        var entries = await db.StockCostEntries.AsNoTracking()
            .OrderBy(entry => entry.SignedCostValue)
            .ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, entries.Count);
        Assert.All(entries, entry =>
        {
            Assert.Null(entry.StockMovementId);
            Assert.Equal(posted.Id, entry.StockValuationOpeningId);
            Assert.Equal(StockCostEntrySource.OpeningValuation, entry.Source);
            Assert.Equal(posted.PostedAtUtc, entry.ValuedAtUtc);
        });
        Assert.Equal([43.21m, 250m], entries.Select(entry => entry.SignedCostValue));

        var values = await GetAsync<List<StockValueResponse>>(client, "/api/inventory/stock/value");
        Assert.Equal(2, values.Count);
        Assert.Contains(values, value => value.OnHandValue == 250m && value.AverageUnitCost == 25m);
        Assert.Contains(values, value => value.OnHandValue == 43.21m);
    }

    [Fact]
    public async Task ASecondActiveOpening_IsRefusedByTheApplicationAndByTheDatabase()
    {
        var masters = await CreateMastersAsync("ONCE");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        await PostOpeningStockAsync(client, masters, 6m, 10m);
        await PostValuationOpeningAsync(client, (masters, 10m));

        var second = await CreateValuationOpeningAsync(client, (masters, 11m));
        using var response = await client.PostEmptyAsync(
            $"/api/inventory/stock-valuation-openings/{second.Id}/post");
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(
            InventoryErrorCodes.ValuationAlreadyActivated,
            (await response.ReadProblemAsync()).Code);

        // The filtered unique index is the barrier behind the lifecycle check, so even a write
        // that bypasses the application cannot activate valuation twice.
        await using var db = CreateDbContext();
        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 UPDATE "StockValuationOpenings"
                 SET "Status" = 'Posted', "PostedAtUtc" = {UtcNow}
                 WHERE "Id" = {second.Id}
                 """,
                TestContext.Current.CancellationToken));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, exception.SqlState);
        Assert.Equal("UX_StockValuationOpenings_ActivePosted", exception.ConstraintName);
    }

    [Fact]
    public async Task AnUnusedOpening_CanBeReversedAndReplaced_ThenBecomesLockedOnceUsed()
    {
        var masters = await CreateMastersAsync("REV-OPEN");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        await PostOpeningStockAsync(client, masters, 8m, 10m);
        var mistaken = await PostValuationOpeningAsync(client, (masters, 100m));

        using var reverse = await client.PostEmptyAsync(
            $"/api/inventory/stock-valuation-openings/{mistaken.Id}/reverse");
        reverse.EnsureSuccessStatusCode();
        Assert.Equal(
            StockDocumentStatus.Reversed,
            (await reverse.ReadAsync<StockValuationOpeningResponse>()).Status);

        await using (var db = CreateDbContext())
        {
            var entries = await db.StockCostEntries.AsNoTracking()
                .ToListAsync(TestContext.Current.CancellationToken);
            Assert.Equal(2, entries.Count);
            Assert.Equal(0m, entries.Sum(entry => entry.SignedCostValue));
            Assert.Contains(entries, entry =>
                entry.Source == StockCostEntrySource.OpeningValuationReversal
                && entry.ReversalOfStockCostEntryId is not null);
        }

        var unvalued = await GetAsync<StockValuationStatusResponse>(
            client, "/api/inventory/stock-valuation-openings/status");
        Assert.False(unvalued.IsActivated);

        // A replacement may be posted after that safe reversal, and once it has been used by a
        // real movement it can no longer be withdrawn.
        var corrected = await PostValuationOpeningAsync(client, (masters, 10m));
        await PostAdjustmentAsync(client, masters, 2m, StockMovementDirection.In, unitCost: 12m);

        using var lateReverse = await client.PostEmptyAsync(
            $"/api/inventory/stock-valuation-openings/{corrected.Id}/reverse");
        Assert.Equal(HttpStatusCode.Conflict, lateReverse.StatusCode);
        Assert.Equal(
            InventoryErrorCodes.ValuationInUse, (await lateReverse.ReadProblemAsync()).Code);
    }

    [Fact]
    public async Task AfterCutover_GoodsReceiptPostAndReversalWriteExactlyOppositeCostEntries()
    {
        var masters = await CreateMastersAsync("GRN-COST");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        await PostOpeningStockAsync(client, masters, 10m, 25m);
        await PostValuationOpeningAsync(client, (masters, 25m));

        // 2.125 * 40.004 = 85.0085, rounding away from zero to 85.01.
        var receipt = await PostGoodsReceiptAsync(client, masters, 2.125m, 40.004m);

        await using (var db = CreateDbContext())
        {
            var entry = await db.StockCostEntries.AsNoTracking()
                .SingleAsync(item => item.Source == StockCostEntrySource.GoodsReceipt,
                    TestContext.Current.CancellationToken);
            Assert.Equal(85.01m, entry.SignedCostValue);
            Assert.Equal(2.125m, entry.SignedQuantity);
            Assert.NotNull(entry.StockMovementId);
            Assert.Equal(Assert.Single(receipt.Lines).LineTotal, entry.SignedCostValue);
        }

        using var reverse = await client.PostEmptyAsync(
            $"/api/inventory/goods-receipts/{receipt.Id}/reverse");
        reverse.EnsureSuccessStatusCode();

        await using (var db = CreateDbContext())
        {
            var counter = await db.StockCostEntries.AsNoTracking()
                .SingleAsync(item => item.Source == StockCostEntrySource.Reversal,
                    TestContext.Current.CancellationToken);
            Assert.Equal(-85.01m, counter.SignedCostValue);
            Assert.NotNull(counter.ReversalOfStockCostEntryId);
        }

        var value = Assert.Single(await GetAsync<List<StockValueResponse>>(
            client, "/api/inventory/stock/value"));
        Assert.Equal(10m, value.OnHandQuantity);
        Assert.Equal(250m, value.OnHandValue);
    }

    [Fact]
    public async Task SupplierReturn_ConsumesTheCurrentAverage_WhilePayableCreditStaysReceiptDerived()
    {
        var masters = await CreateMastersAsync("SRT-DIVERGE");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        // 10 units valued at 50, then 10 received at 100: the pair now carries 20 units worth
        // 1500, an average of 75 — no longer the 100 the receipt charged.
        await PostOpeningStockAsync(client, masters, 10m, 50m);
        await PostValuationOpeningAsync(client, (masters, 50m));
        var receipt = await PostGoodsReceiptAsync(client, masters, 10m, 100m);

        var supplierReturn = await PostSupplierReturnAsync(client, receipt, 4m);

        await using (var db = CreateDbContext())
        {
            // The warehouse gives up what it carries: 4 at the current average of 75.
            var entry = await db.StockCostEntries.AsNoTracking()
                .SingleAsync(item => item.Source == StockCostEntrySource.SupplierReturn,
                    TestContext.Current.CancellationToken);
            Assert.Equal(-300m, entry.SignedCostValue);
            Assert.Equal(-4m, entry.SignedQuantity);

            // The supplier is owed back what the receipt charged: 4 at 100. The two figures are
            // different facts about different things, and they are allowed to disagree.
            var credit = await db.FinancialMovements.AsNoTracking()
                .SingleAsync(
                    movement => movement.SupplierReturnId == supplierReturn.Id
                                && movement.Kind == FinancialMovementKind.SupplierReturnCredit,
                    TestContext.Current.CancellationToken);
            Assert.Equal(-400m, credit.SignedAmount);
            Assert.NotEqual(Math.Abs(entry.SignedCostValue), Math.Abs(credit.SignedAmount));
        }

        // The INV-05C payable behaviour is untouched: the line still records the credit it was
        // allocated, and the document still totals it.
        Assert.Equal(400m, supplierReturn.TotalAmount);
        Assert.Equal(400m, Assert.Single(supplierReturn.Lines).LineTotal);

        var afterReturn = Assert.Single(await GetAsync<List<StockValueResponse>>(
            client, "/api/inventory/stock/value"));
        Assert.Equal(16m, afterReturn.OnHandQuantity);
        Assert.Equal(1200m, afterReturn.OnHandValue);
        Assert.Equal(75m, afterReturn.AverageUnitCost);
    }

    [Fact]
    public async Task SupplierReturnReversal_RestoresThePersistedCostEvenAfterTheAverageMoved()
    {
        var masters = await CreateMastersAsync("SRT-REV");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        await PostOpeningStockAsync(client, masters, 10m, 50m);
        await PostValuationOpeningAsync(client, (masters, 50m));
        var receipt = await PostGoodsReceiptAsync(client, masters, 10m, 100m);
        var supplierReturn = await PostSupplierReturnAsync(client, receipt, 4m);

        // A dearer purchase lands between the return and its reversal, lifting the average from
        // 75 to 100. The reversal must still give back the 300 the return actually took, not the
        // 400 that today's average would produce.
        await PostGoodsReceiptAsync(client, masters, 4m, 200m);

        using var reverse = await client.PostEmptyAsync(
            $"/api/inventory/supplier-returns/{supplierReturn.Id}/reverse");
        reverse.EnsureSuccessStatusCode();

        await using var db = CreateDbContext();
        var counter = await db.StockCostEntries.AsNoTracking()
            .SingleAsync(entry => entry.Source == StockCostEntrySource.Reversal,
                TestContext.Current.CancellationToken);
        Assert.Equal(300m, counter.SignedCostValue);
        Assert.Equal(4m, counter.SignedQuantity);
        Assert.NotNull(counter.ReversalOfStockCostEntryId);

        // The payable credit reversal likewise restores the persisted commercial amount.
        var creditReversal = await db.FinancialMovements.AsNoTracking()
            .SingleAsync(
                movement => movement.SupplierReturnId == supplierReturn.Id
                            && movement.Kind == FinancialMovementKind.SupplierReturnCreditReversal,
                TestContext.Current.CancellationToken);
        Assert.Equal(400m, creditReversal.SignedAmount);

        var value = Assert.Single(await GetAsync<List<StockValueResponse>>(
            client, "/api/inventory/stock/value"));
        Assert.Equal(24m, value.OnHandQuantity);
        Assert.Equal(2300m, value.OnHandValue);
    }

    [Fact]
    public async Task SupplierReturnEmptyingThePair_TakesTheWholeRemainingValueAndLeavesNoneBehind()
    {
        var masters = await CreateMastersAsync("SRT-ZERO");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        await PostOpeningStockAsync(client, masters, 10m, 50m);
        await PostValuationOpeningAsync(client, (masters, 50m));
        var receipt = await PostGoodsReceiptAsync(client, masters, 10m, 100m);

        // Ten units leave at the blended average of 75, leaving 10 units carrying 750.
        await PostAdjustmentAsync(client, masters, 10m, StockMovementDirection.Out);

        // Returning the receipt in full empties the pair, so the return takes the whole remaining
        // 750 rather than its own rounding — value reaches zero exactly when quantity does (I3).
        var supplierReturn = await PostSupplierReturnAsync(client, receipt, 10m);

        var emptied = Assert.Single(await GetAsync<List<StockValueResponse>>(
            client, "/api/inventory/stock/value?includeZero=true"));
        Assert.Equal(0m, emptied.OnHandQuantity);
        Assert.Equal(0m, emptied.OnHandValue);
        Assert.Null(emptied.AverageUnitCost);

        await using var db = CreateDbContext();
        var entry = await db.StockCostEntries.AsNoTracking()
            .SingleAsync(item => item.Source == StockCostEntrySource.SupplierReturn,
                TestContext.Current.CancellationToken);
        Assert.Equal(-750m, entry.SignedCostValue);

        // The supplier is still credited the receipt line's full rounded total, unchanged by what
        // the warehouse happened to be carrying.
        var credit = await db.FinancialMovements.AsNoTracking()
            .SingleAsync(
                movement => movement.SupplierReturnId == supplierReturn.Id
                            && movement.Kind == FinancialMovementKind.SupplierReturnCredit,
                TestContext.Current.CancellationToken);
        Assert.Equal(-1000m, credit.SignedAmount);

        Assert.True(
            await db.StockCostEntries.AsNoTracking()
                .SumAsync(item => item.SignedCostValue, TestContext.Current.CancellationToken)
            >= 0m);
    }

    [Fact]
    public async Task AfterCutover_EveryMovementHasExactlyOneCostEntryAndNoneBeforeIt()
    {
        var masters = await CreateMastersAsync("I4B");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        await PostOpeningStockAsync(client, masters, 10m, 25m);
        var cutover = await PostValuationOpeningAsync(client, (masters, 25m));
        await PostGoodsReceiptAsync(client, masters, 2m, 30m);
        await PostAdjustmentAsync(client, masters, 1m, StockMovementDirection.Out);

        await using var db = CreateDbContext();
        var movements = await db.StockMovements.AsNoTracking()
            .ToListAsync(TestContext.Current.CancellationToken);
        var entriesByMovement = await db.StockCostEntries.AsNoTracking()
            .Where(entry => entry.StockMovementId != null)
            .GroupBy(entry => entry.StockMovementId!.Value)
            .Select(group => new { MovementId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.MovementId, item => item.Count,
                TestContext.Current.CancellationToken);

        Assert.Equal(3, movements.Count);
        foreach (var movement in movements)
        {
            var expected = movement.PostedAtUtc >= cutover.PostedAtUtc!.Value ? 1 : 0;
            Assert.Equal(expected, entriesByMovement.GetValueOrDefault(movement.Id, 0));
        }
    }

    [Fact]
    public async Task AfterCutover_AnInboundAdjustmentWithoutAUnitCostIsRefusedRatherThanValuedAtZero()
    {
        var masters = await CreateMastersAsync("NO-COST");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        await PostOpeningStockAsync(client, masters, 10m, 25m);
        await PostValuationOpeningAsync(client, (masters, 25m));

        var draft = await CreateAdjustmentAsync(
            client, masters, 5m, StockMovementDirection.In, unitCost: null);
        using var response = await client.PostEmptyAsync(
            $"/api/inventory/adjustments/{draft.Id}/post");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(
            InventoryErrorCodes.MissingUnitCost, (await response.ReadProblemAsync()).Code);

        await using var db = CreateDbContext();
        Assert.Equal(
            1, await db.StockMovements.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(
            StockDocumentStatus.Draft,
            await db.StockDocuments.AsNoTracking()
                .Where(document => document.Id == draft.Id)
                .Select(document => document.Status)
                .SingleAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task OutboundConsumesTheMovingAverage_AndValueReachesZeroExactlyWhenQuantityDoes()
    {
        var masters = await CreateMastersAsync("AVERAGE");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        await PostOpeningStockAsync(client, masters, 3m, 10m);
        await PostValuationOpeningAsync(client, (masters, 10m));

        // 3 at 10.00 plus 4 at 5.00 is 7 units worth 50.00: an average of 7.142857... per unit,
        // which never divides cleanly into cents.
        await PostGoodsReceiptAsync(client, masters, 4m, 5m);

        await PostAdjustmentAsync(client, masters, 1m, StockMovementDirection.Out);
        var afterOne = Assert.Single(await GetAsync<List<StockValueResponse>>(
            client, "/api/inventory/stock/value"));
        Assert.Equal(6m, afterOne.OnHandQuantity);
        Assert.Equal(50m - 7.14m, afterOne.OnHandValue);

        // The line that empties the pair takes the whole remaining value, so the accumulated
        // rounding drift settles instead of stranding cents (invariant I3).
        await PostAdjustmentAsync(client, masters, 6m, StockMovementDirection.Out);

        var emptied = Assert.Single(await GetAsync<List<StockValueResponse>>(
            client, "/api/inventory/stock/value?includeZero=true"));
        Assert.Equal(0m, emptied.OnHandQuantity);
        Assert.Equal(0m, emptied.OnHandValue);
        Assert.Null(emptied.AverageUnitCost);

        await using var db = CreateDbContext();
        var perPair = await db.StockCostEntries.AsNoTracking()
            .GroupBy(entry => new { entry.ProductId, entry.WarehouseId })
            .Select(group => group.Sum(entry => entry.SignedCostValue))
            .ToListAsync(TestContext.Current.CancellationToken);
        Assert.All(perPair, value => Assert.True(value >= 0m));
    }

    [Fact]
    public async Task QuantityWhoseRoundedValueIsZero_IsRefusedRatherThanEnteringStockUnvalued()
    {
        var valued = await CreateMastersAsync("VALUED");
        var other = await CreateMastersAsync("SUB-CENT");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        await PostOpeningStockAsync(client, valued, 5m, 10m);
        await PostValuationOpeningAsync(client, (valued, 10m));

        // 2 * 0.001 rounds to 0.00 at two decimals. Letting it in would put quantity into a pair
        // with no value, which nothing could ever be issued from and which breaks I3 outright.
        var refused = await CreateAdjustmentAsync(
            client, other, 2m, StockMovementDirection.In, unitCost: 0.001m);
        using var response = await client.PostEmptyAsync(
            $"/api/inventory/adjustments/{refused.Id}/post");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(
            InventoryErrorCodes.InsufficientCost, (await response.ReadProblemAsync()).Code);

        await using var db = CreateDbContext();
        Assert.False(await db.StockMovements.AsNoTracking().AnyAsync(
            movement => movement.ProductId == other.Product.Id,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReversingAnInboundWhoseValueWasSinceConsumed_IsRefusedRatherThanGoingNegative()
    {
        var masters = await CreateMastersAsync("REV-DRIFT");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        // 10 units valued at 50 each, then 10 more received at 100 each: one pair, two price
        // pools, an average of 75.
        await PostOpeningStockAsync(client, masters, 10m, 50m);
        await PostValuationOpeningAsync(client, (masters, 50m));
        var receipt = await PostGoodsReceiptAsync(client, masters, 10m, 100m);

        // Ten units leave at the blended average, consuming 750 rather than the 1000 the receipt
        // brought in. Giving the receipt's persisted 1000 back would leave the pair at zero
        // quantity and minus 250 of value.
        await PostAdjustmentAsync(client, masters, 10m, StockMovementDirection.Out);

        using var reverse = await client.PostEmptyAsync(
            $"/api/inventory/goods-receipts/{receipt.Id}/reverse");

        Assert.Equal(HttpStatusCode.Conflict, reverse.StatusCode);
        Assert.Equal(
            InventoryErrorCodes.InsufficientCost, (await reverse.ReadProblemAsync()).Code);

        await using var db = CreateDbContext();
        var value = await db.StockCostEntries.AsNoTracking()
            .SumAsync(entry => entry.SignedCostValue, TestContext.Current.CancellationToken);
        Assert.Equal(750m, value);
        Assert.Equal(
            10m,
            await db.StockMovements.AsNoTracking()
                .SumAsync(movement => movement.SignedQuantity,
                    TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReversingAnInboundThatIsStillIntact_GivesBackExactlyWhatItBroughtIn()
    {
        var masters = await CreateMastersAsync("REV-INTACT");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        await PostOpeningStockAsync(client, masters, 10m, 50m);
        await PostValuationOpeningAsync(client, (masters, 50m));
        var receipt = await PostGoodsReceiptAsync(client, masters, 10m, 100m);

        using var reverse = await client.PostEmptyAsync(
            $"/api/inventory/goods-receipts/{receipt.Id}/reverse");
        reverse.EnsureSuccessStatusCode();

        var value = Assert.Single(await GetAsync<List<StockValueResponse>>(
            client, "/api/inventory/stock/value"));
        Assert.Equal(10m, value.OnHandQuantity);
        Assert.Equal(500m, value.OnHandValue);
        Assert.Equal(50m, value.AverageUnitCost);
    }

    [Fact]
    public async Task ConcurrentCutoverAndPosting_CannotCommitAMovementOnTheWrongSideOfTheBoundary()
    {
        var masters = await CreateMastersAsync("RACE");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        await PostOpeningStockAsync(client, masters, 10m, 25m);
        var opening = await CreateValuationOpeningAsync(client, (masters, 25m));
        var receipt = await CreateGoodsReceiptAsync(client, masters, 2m, 30m);

        var results = await RaceAsync(
            () => client.PostEmptyAsync(
                $"/api/inventory/stock-valuation-openings/{opening.Id}/post"),
            () => client.PostEmptyAsync($"/api/inventory/goods-receipts/{receipt.Id}/post"));

        try
        {
            Assert.True(
                results[0].IsSuccessStatusCode,
                "The cutover must commit: the receipt either precedes it or is refused, but "
                + "neither outcome changes the set of pairs it has to cover.");

            await using var db = CreateDbContext();
            var cutoverAtUtc = await db.StockValuationOpenings.AsNoTracking()
                .Where(item => item.Status == StockDocumentStatus.Posted)
                .Select(item => item.PostedAtUtc!.Value)
                .SingleAsync(TestContext.Current.CancellationToken);
            var movements = await db.StockMovements.AsNoTracking()
                .Where(movement => movement.SourceType == StockMovementSourceType.PurchaseReceipt)
                .ToListAsync(TestContext.Current.CancellationToken);

            // Whichever side won, I4b holds exactly: a movement carries a cost entry if and only
            // if it is stamped at or after the cutover. The outcome that would break it — a
            // movement stamped before the cutover yet committed after it, and therefore valued
            // against a value that did not exist when it was timestamped — cannot occur.
            foreach (var movement in movements)
            {
                var hasCostEntry = await db.StockCostEntries.AsNoTracking().AnyAsync(
                    entry => entry.StockMovementId == movement.Id,
                    TestContext.Current.CancellationToken);
                Assert.Equal(movement.PostedAtUtc >= cutoverAtUtc, hasCostEntry);
            }

            if (!results[1].IsSuccessStatusCode)
            {
                Assert.Equal(HttpStatusCode.Conflict, results[1].StatusCode);
                Assert.Empty(movements);
            }
        }
        finally
        {
            foreach (var result in results)
            {
                result.Dispose();
            }
        }
    }

    [Fact]
    public async Task ValuationEndpoints_RequireAuthentication()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var anonymous = factory.CreateClient();

        using var status = await anonymous.GetAsync(
            "/api/inventory/stock-valuation-openings/status", TestContext.Current.CancellationToken);
        using var value = await anonymous.GetAsync(
            "/api/inventory/stock/value", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, status.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, value.StatusCode);
    }

    [Fact]
    public async Task Coverage_ListsThePairsHoldingStockAndSuggestsTheLastPurchasePrice()
    {
        var masters = await CreateMastersAsync("SUGGEST");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        await PostOpeningStockAsync(client, masters, 5m, 10m);
        await PostGoodsReceiptAsync(client, masters, 2m, 41.5m);

        var coverage = Assert.Single(await GetAsync<List<StockValuationCoverageResponse>>(
            client, "/api/inventory/stock-valuation-openings/coverage"));

        Assert.Equal(masters.Product.Id, coverage.ProductId);
        Assert.Equal(7m, coverage.OnHandQuantity);
        Assert.Equal(41.5m, coverage.SuggestedUnitCost);
    }

    private static async Task<T> GetAsync<T>(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<T>();
    }

    private static async Task<StockValuationOpeningResponse> CreateValuationOpeningAsync(
        HttpClient client,
        params (Masters Masters, decimal UnitCost)[] lines)
    {
        using var response = await client.PostJsonAsync(
            "/api/inventory/stock-valuation-openings",
            new StockValuationOpeningWriteRequest(
                OperationDate,
                "INV-06A açılış değerlemesi",
                lines.Select(line => new StockValuationOpeningLineWriteRequest(
                    line.Masters.Product.Id, line.Masters.Warehouse.Id, line.UnitCost)).ToArray()));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<StockValuationOpeningResponse>();
    }

    private static async Task<StockValuationOpeningResponse> PostValuationOpeningAsync(
        HttpClient client,
        params (Masters Masters, decimal UnitCost)[] lines)
    {
        var draft = await CreateValuationOpeningAsync(client, lines);
        using var response = await client.PostEmptyAsync(
            $"/api/inventory/stock-valuation-openings/{draft.Id}/post");
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<StockValuationOpeningResponse>();
    }

    private static async Task<StockDocumentResponse> PostOpeningStockAsync(
        HttpClient client,
        Masters masters,
        decimal quantity,
        decimal unitCost)
    {
        using var create = await client.PostJsonAsync(
            "/api/inventory/opening-stock-documents",
            new StockDocumentWriteRequest(
                OperationDate,
                StockAdjustmentReasonCode.OpeningBalance,
                "Açılış stoku",
                [
                    new StockDocumentLineWriteRequest(
                        masters.Product.Id, masters.Warehouse.Id, quantity,
                        StockMovementDirection.In, unitCost),
                ]));
        create.EnsureSuccessStatusCode();
        var draft = await create.ReadAsync<StockDocumentResponse>();

        using var post = await client.PostEmptyAsync(
            $"/api/inventory/opening-stock-documents/{draft.Id}/post");
        post.EnsureSuccessStatusCode();
        return await post.ReadAsync<StockDocumentResponse>();
    }

    private static async Task<StockDocumentResponse> CreateAdjustmentAsync(
        HttpClient client,
        Masters masters,
        decimal quantity,
        StockMovementDirection direction,
        decimal? unitCost)
    {
        using var create = await client.PostJsonAsync(
            "/api/inventory/adjustments",
            new StockDocumentWriteRequest(
                OperationDate,
                StockAdjustmentReasonCode.Correction,
                "Stok düzeltmesi",
                [
                    new StockDocumentLineWriteRequest(
                        masters.Product.Id, masters.Warehouse.Id, quantity, direction, unitCost),
                ]));
        create.EnsureSuccessStatusCode();
        return await create.ReadAsync<StockDocumentResponse>();
    }

    private static async Task<StockDocumentResponse> PostAdjustmentAsync(
        HttpClient client,
        Masters masters,
        decimal quantity,
        StockMovementDirection direction,
        decimal? unitCost = null)
    {
        var draft = await CreateAdjustmentAsync(client, masters, quantity, direction, unitCost);
        using var post = await client.PostEmptyAsync(
            $"/api/inventory/adjustments/{draft.Id}/post");
        post.EnsureSuccessStatusCode();
        return await post.ReadAsync<StockDocumentResponse>();
    }

    private static async Task<GoodsReceiptResponse> CreateGoodsReceiptAsync(
        HttpClient client,
        Masters masters,
        decimal quantity,
        decimal unitPrice)
    {
        var supplier = await CreateSupplierAsync(client);
        using var response = await client.PostJsonAsync(
            "/api/inventory/goods-receipts",
            new GoodsReceiptWriteRequest(
                supplier.Id,
                masters.Warehouse.Id,
                OperationDate,
                "TRY",
                null,
                null,
                null,
                "INV-06A mal kabulü",
                [new GoodsReceiptLineWriteRequest(masters.Product.Id, quantity, unitPrice)]));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<GoodsReceiptResponse>();
    }

    private static async Task<GoodsReceiptResponse> PostGoodsReceiptAsync(
        HttpClient client,
        Masters masters,
        decimal quantity,
        decimal unitPrice)
    {
        var draft = await CreateGoodsReceiptAsync(client, masters, quantity, unitPrice);
        using var post = await client.PostEmptyAsync(
            $"/api/inventory/goods-receipts/{draft.Id}/post");
        post.EnsureSuccessStatusCode();
        return await post.ReadAsync<GoodsReceiptResponse>();
    }

    private static async Task<SupplierReturnResponse> PostSupplierReturnAsync(
        HttpClient client,
        GoodsReceiptResponse receipt,
        decimal quantity)
    {
        using var create = await client.PostJsonAsync(
            "/api/inventory/supplier-returns",
            new SupplierReturnWriteRequest(
                receipt.Id,
                OperationDate,
                null,
                "INV-06A tedarikçi iadesi",
                [
                    new SupplierReturnLineWriteRequest(
                        receipt.Lines.Single().Id, quantity),
                ]));
        create.EnsureSuccessStatusCode();
        var draft = await create.ReadAsync<SupplierReturnResponse>();

        using var post = await client.PostEmptyAsync(
            $"/api/inventory/supplier-returns/{draft.Id}/post");
        post.EnsureSuccessStatusCode();
        return await post.ReadAsync<SupplierReturnResponse>();
    }

    private static async Task<PartyResponse> CreateSupplierAsync(HttpClient client)
    {
        using var response = await client.PostJsonAsync(
            "/api/parties",
            new PartyWriteRequest(
                $"Supplier {Guid.NewGuid():N}"[..28],
                PartyKind.Organization,
                [PartyRole.Supplier]));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<PartyResponse>();
    }

    private async Task<Masters> CreateMastersAsync(string suffix)
    {
        await using var db = CreateDbContext();
        var unit = UnitOfMeasure.Create(
            new UnitOfMeasureDetails($"U-{suffix}", $"Unit {suffix}", 6), UtcNow);
        var product = Product.Create(
            new ProductDetails($"P-{suffix}", $"Product {suffix}", unit.Id), UtcNow);
        var warehouse = Warehouse.Create(
            new WarehouseDetails($"W-{suffix}", $"Warehouse {suffix}"), UtcNow);
        db.AddRange(unit, product, warehouse);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return new(product, unit, warehouse);
    }

    /// <summary>Releases every operation at the same instant, so the race is real.</summary>
    private static async Task<HttpResponseMessage[]> RaceAsync(
        params Func<Task<HttpResponseMessage>>[] operations)
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var arrivals = operations
            .Select(_ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously))
            .ToArray();
        var running = operations
            .Select((operation, index) => RunAsync(operation, arrivals[index]))
            .ToArray();

        await Task.WhenAll(arrivals.Select(arrival => arrival.Task));
        release.SetResult();
        return await Task.WhenAll(running);

        async Task<HttpResponseMessage> RunAsync(
            Func<Task<HttpResponseMessage>> operation,
            TaskCompletionSource arrival)
        {
            await Task.Yield();
            arrival.SetResult();
            await release.Task;
            return await operation();
        }
    }

    private ConstructionErpDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<ConstructionErpDbContext>()
            .UseNpgsql(database.ConnectionString)
            .Options);

    private sealed record Masters(Product Product, UnitOfMeasure Unit, Warehouse Warehouse);
}
