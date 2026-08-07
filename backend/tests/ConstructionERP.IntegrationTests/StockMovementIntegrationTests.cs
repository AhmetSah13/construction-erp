using System.Net;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Domain.Inventory;
using ConstructionERP.Infrastructure.Persistence;
using ConstructionERP.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ConstructionERP.IntegrationTests;

[Collection(ApiCollectionDefinition.Name)]
public sealed class StockMovementIntegrationTests(PostgresDatabaseFixture database) : IAsyncLifetime
{
    private static readonly DateTime PostedAt = new(2026, 8, 2, 10, 0, 0, DateTimeKind.Utc);

    public async ValueTask InitializeAsync() => await database.ResetApplicationDataAsync();
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task OnHand_IsDerivedByPostedAt_NotHistoricalDocumentDate()
    {
        var masters = await CreateMastersAsync("DERIVED", 3);
        await PostAsync(Movement(masters, 10m, StockMovementDirection.In, PostedAt,
            new DateOnly(2025, 1, 1)));
        await PostAsync(Movement(masters, 4m, StockMovementDirection.Out, PostedAt.AddHours(1),
            new DateOnly(2024, 1, 1)));

        var repository = new TestRepositoryScope(database.ConnectionString);
        await using (repository)
        {
            var beforeSecondPost = await repository.Repository.GetOnHandAsync(
                new StockSummaryCriteria(masters.Product.Id, masters.Warehouse.Id,
                    PostedAt.AddMinutes(30), IncludeZero: false),
                TestContext.Current.CancellationToken);
            var current = await repository.Repository.GetOnHandAsync(
                new StockSummaryCriteria(masters.Product.Id, masters.Warehouse.Id,
                    AsOfUtc: null, IncludeZero: false),
                TestContext.Current.CancellationToken);

            Assert.Equal(10m, Assert.Single(beforeSecondPost).OnHandQuantity);
            Assert.Equal(6m, Assert.Single(current).OnHandQuantity);
        }
    }

    [Fact]
    public async Task Post_RejectsNegativeStockWithoutWritingPartialRows()
    {
        var masters = await CreateMastersAsync("NEG", 3);
        await PostAsync(Movement(masters, 5m, StockMovementDirection.In, PostedAt));
        var rejected = Movement(masters, 6m, StockMovementDirection.Out, PostedAt.AddMinutes(1));

        var exception = await Assert.ThrowsAsync<InventoryOperationException>(() => PostAsync(rejected));

        Assert.Equal(InventoryErrorCodes.InsufficientStock, exception.Code);
        await using var dbContext = CreateDbContext();
        Assert.Equal(1, await dbContext.StockMovements.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(5m, await dbContext.StockMovements.SumAsync(
            movement => movement.SignedQuantity, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ConcurrentLastStock_OnlyOneStockOutSucceeds()
    {
        var masters = await CreateMastersAsync("RACE", 0);
        await PostAsync(Movement(masters, 10m, StockMovementDirection.In, PostedAt));

        var first = TryPostAsync(masters, 7m, PostedAt.AddMinutes(1));
        var second = TryPostAsync(masters, 7m, PostedAt.AddMinutes(1));
        var results = await Task.WhenAll(first, second);

        Assert.Single(results, result => result is null);
        var failure = Assert.Single(results, result => result is not null);
        Assert.Equal(InventoryErrorCodes.InsufficientStock,
            Assert.IsType<InventoryOperationException>(failure).Code);

        await using var repository = new TestRepositoryScope(database.ConnectionString);
        var summary = await repository.Repository.GetOnHandAsync(
            new StockSummaryCriteria(masters.Product.Id, masters.Warehouse.Id, null, false),
            TestContext.Current.CancellationToken);
        Assert.Equal(3m, Assert.Single(summary).OnHandQuantity);
    }

    [Fact]
    public async Task ConcurrentStockOutAndInboundReversal_CannotProduceNegativeStock()
    {
        var masters = await CreateMastersAsync("REVERSE-RACE", 0);
        var inbound = Movement(masters, 10m, StockMovementDirection.In, PostedAt);
        await PostAsync(inbound);

        var stockOut = TryPostAsync(masters, 10m, PostedAt.AddMinutes(1));
        var reversal = TryPostAsync(Reversal(inbound, PostedAt.AddMinutes(1)));
        var results = await Task.WhenAll(stockOut, reversal);

        Assert.Single(results, result => result is null);
        var failure = Assert.Single(results, result => result is not null);
        Assert.Equal(InventoryErrorCodes.InsufficientStock,
            Assert.IsType<InventoryOperationException>(failure).Code);

        await using var repository = new TestRepositoryScope(database.ConnectionString);
        var summary = await repository.Repository.GetOnHandAsync(
            new StockSummaryCriteria(masters.Product.Id, masters.Warehouse.Id, null, true),
            TestContext.Current.CancellationToken);
        Assert.Equal(0m, Assert.Single(summary).OnHandQuantity);
    }

    [Fact]
    public async Task OppositeInputOrder_UsesDeterministicLocksAndDoesNotDeadlock()
    {
        var firstMasters = await CreateMastersAsync("LOCK-A", 0);
        var secondMasters = await CreateMastersAsync("LOCK-B", 0);
        await PostAsync(
            Movement(firstMasters, 20m, StockMovementDirection.In, PostedAt),
            Movement(secondMasters, 20m, StockMovementDirection.In, PostedAt));

        var firstBatch = new[]
        {
            Movement(firstMasters, 3m, StockMovementDirection.Out, PostedAt.AddMinutes(1)),
            Movement(secondMasters, 3m, StockMovementDirection.Out, PostedAt.AddMinutes(1)),
        };
        var secondBatch = new[]
        {
            Movement(secondMasters, 4m, StockMovementDirection.Out, PostedAt.AddMinutes(2)),
            Movement(firstMasters, 4m, StockMovementDirection.Out, PostedAt.AddMinutes(2)),
        };

        await Task.WhenAll(PostAsync(firstBatch), PostAsync(secondBatch));

        await using var repository = new TestRepositoryScope(database.ConnectionString);
        var summary = await repository.Repository.GetOnHandAsync(
            new StockSummaryCriteria(null, null, null, false),
            TestContext.Current.CancellationToken);
        Assert.All(summary, item => Assert.Equal(13m, item.OnHandQuantity));
    }

    [Fact]
    public async Task PostgreSql_RejectsASecondReversalOfTheSameMovement()
    {
        var masters = await CreateMastersAsync("REV", 3);
        var original = Movement(masters, 8m, StockMovementDirection.In, PostedAt);
        await PostAsync(original);
        var first = Reversal(original, PostedAt.AddMinutes(1));
        await PostAsync(first);
        var second = Reversal(original, PostedAt.AddMinutes(2));

        await using var dbContext = CreateDbContext();
        dbContext.StockMovements.Add(second);
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() =>
            dbContext.SaveChangesAsync(TestContext.Current.CancellationToken));

        var postgres = Assert.IsType<PostgresException>(exception.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, postgres.SqlState);
        Assert.Equal("UX_StockMovements_ReversalOfStockMovementId", postgres.ConstraintName);
    }

    [Fact]
    public async Task PostgreSql_RejectsDuplicateAuthoritativeSource()
    {
        var masters = await CreateMastersAsync("SOURCE", 3);
        var sourceDocumentId = Guid.CreateVersion7();
        var sourceLineId = Guid.CreateVersion7();
        var first = Movement(masters, 1m, StockMovementDirection.In, PostedAt,
            sourceDocumentId: sourceDocumentId, sourceLineId: sourceLineId);
        await PostAsync(first);
        var duplicate = Movement(masters, 2m, StockMovementDirection.In, PostedAt.AddMinutes(1),
            sourceDocumentId: sourceDocumentId, sourceLineId: sourceLineId);

        await using var dbContext = CreateDbContext();
        dbContext.StockMovements.Add(duplicate);
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() =>
            dbContext.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Equal(PostgresErrorCodes.UniqueViolation,
            Assert.IsType<PostgresException>(exception.InnerException).SqlState);
    }

    [Fact]
    public async Task PostgreSql_RejectsZeroQuantityAtTheConstraint()
    {
        var masters = await CreateMastersAsync("DB-QUANTITY", 6);

        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertRawMovementAsync(masters, masters.Product.Id, 0m));

        Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
        Assert.Equal("CK_StockMovements_NonZeroQuantity", exception.ConstraintName);
    }

    [Fact]
    public async Task PostgreSql_RejectsQuantityBeyondNumericPrecision()
    {
        var masters = await CreateMastersAsync("DB-BOUND", 6);

        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertRawMovementAsync(masters, masters.Product.Id, 1_000_000_000_000m));

        Assert.Equal(PostgresErrorCodes.NumericValueOutOfRange, exception.SqlState);
    }

    [Fact]
    public async Task PostgreSql_RejectsMissingProductAtTheForeignKey()
    {
        var masters = await CreateMastersAsync("DB-FK", 6);

        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertRawMovementAsync(masters, Guid.CreateVersion7(), 1m));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, exception.SqlState);
        Assert.Equal("FK_StockMovements_Products_ProductId", exception.ConstraintName);
    }

    [Fact]
    public async Task ReadEndpoints_AreAuthorizedAndReturnLedgerAndSummary()
    {
        var masters = await CreateMastersAsync("API", 2);
        await PostAsync(Movement(masters, 2.25m, StockMovementDirection.In, PostedAt));
        using var factory = new ApiFactory(database.ConnectionString);
        using var anonymous = factory.CreateClient();

        using var unauthorized = await anonymous.GetAsync(
            "/api/inventory/stock/on-hand", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);

        using var client = await factory.CreateAdministratorClientAsync();
        using var summaryResponse = await client.GetAsync(
            $"/api/inventory/stock/on-hand?productId={masters.Product.Id}",
            TestContext.Current.CancellationToken);
        summaryResponse.EnsureSuccessStatusCode();
        var summary = await summaryResponse.ReadAsync<List<StockOnHandResponse>>();
        Assert.Equal(2.25m, Assert.Single(summary).OnHandQuantity);

        using var ledgerResponse = await client.GetAsync(
            $"/api/inventory/stock/movements?warehouseId={masters.Warehouse.Id}",
            TestContext.Current.CancellationToken);
        ledgerResponse.EnsureSuccessStatusCode();
        var ledger = await ledgerResponse.ReadAsync<Application.Common.PagedResult<StockMovementResponse>>();
        Assert.Equal(2.25m, Assert.Single(ledger.Items).SignedQuantity);
    }

    [Fact]
    public async Task Movement_LocksProductBaseUnitAndUnitQuantityScale()
    {
        var masters = await CreateMastersAsync("LOCKED-MASTER", 3);
        var replacementUnit = UnitOfMeasure.Create(
            new UnitOfMeasureDetails("U-REPLACEMENT", "Replacement unit", 3), PostedAt);
        await using (var dbContext = CreateDbContext())
        {
            dbContext.UnitsOfMeasure.Add(replacementUnit);
            await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await PostAsync(Movement(masters, 1.125m, StockMovementDirection.In, PostedAt));
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        using var productUpdate = await client.PutJsonAsync(
            $"/api/inventory/products/{masters.Product.Id}",
            new ProductWriteRequest(
                masters.Product.Code, masters.Product.Name, replacementUnit.Id));
        Assert.Equal(HttpStatusCode.Conflict, productUpdate.StatusCode);
        Assert.Equal(InventoryErrorCodes.BaseUnitLocked,
            (await productUpdate.ReadProblemAsync()).Code);

        using var unitUpdate = await client.PutJsonAsync(
            $"/api/inventory/units-of-measure/{masters.Unit.Id}",
            new UnitOfMeasureWriteRequest(masters.Unit.Code, masters.Unit.Name, 2));
        Assert.Equal(HttpStatusCode.Conflict, unitUpdate.StatusCode);
        Assert.Equal(InventoryErrorCodes.QuantityScaleLocked,
            (await unitUpdate.ReadProblemAsync()).Code);
    }

    [Fact]
    public async Task ArchiveGuards_BlockReferencedUnitNonZeroMastersAndLastWarehouse()
    {
        var masters = await CreateMastersAsync("ARCHIVE-GUARD", 0);
        await PostAsync(Movement(masters, 2m, StockMovementDirection.In, PostedAt));
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        using var unitArchive = await client.PostEmptyAsync(
            $"/api/inventory/units-of-measure/{masters.Unit.Id}/archive");
        Assert.Equal(HttpStatusCode.Conflict, unitArchive.StatusCode);
        Assert.Equal(InventoryErrorCodes.UnitInUse, (await unitArchive.ReadProblemAsync()).Code);

        using var productArchive = await client.PostEmptyAsync(
            $"/api/inventory/products/{masters.Product.Id}/archive");
        Assert.Equal(HttpStatusCode.Conflict, productArchive.StatusCode);
        Assert.Equal(InventoryErrorCodes.NonZeroStock, (await productArchive.ReadProblemAsync()).Code);

        using var warehouseArchive = await client.PostEmptyAsync(
            $"/api/inventory/warehouses/{masters.Warehouse.Id}/archive");
        Assert.Equal(HttpStatusCode.Conflict, warehouseArchive.StatusCode);
        Assert.Equal(InventoryErrorCodes.NonZeroStock, (await warehouseArchive.ReadProblemAsync()).Code);

        await database.ResetApplicationDataAsync();
        using var lastWarehouseArchive = await client.PostEmptyAsync(
            $"/api/inventory/warehouses/{Warehouse.DefaultId}/archive");
        Assert.Equal(HttpStatusCode.Conflict, lastWarehouseArchive.StatusCode);
        Assert.Equal(InventoryErrorCodes.LastActiveWarehouse,
            (await lastWarehouseArchive.ReadProblemAsync()).Code);
    }

    [Fact]
    public async Task ArchivedMasters_RemainReportableButCannotReceiveNewMovements()
    {
        var masters = await CreateMastersAsync("ARCHIVED-HISTORY", 2);
        var original = Movement(masters, 3.25m, StockMovementDirection.In, PostedAt);
        await PostAsync(original);
        await PostAsync(Reversal(original, PostedAt.AddMinutes(1)));
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        using var productArchive = await client.PostEmptyAsync(
            $"/api/inventory/products/{masters.Product.Id}/archive");
        productArchive.EnsureSuccessStatusCode();
        using var unitArchive = await client.PostEmptyAsync(
            $"/api/inventory/units-of-measure/{masters.Unit.Id}/archive");
        unitArchive.EnsureSuccessStatusCode();
        using var warehouseArchive = await client.PostEmptyAsync(
            $"/api/inventory/warehouses/{masters.Warehouse.Id}/archive");
        warehouseArchive.EnsureSuccessStatusCode();

        using var ledgerResponse = await client.GetAsync(
            $"/api/inventory/stock/movements?productId={masters.Product.Id}",
            TestContext.Current.CancellationToken);
        ledgerResponse.EnsureSuccessStatusCode();
        var ledger = await ledgerResponse.ReadAsync<Application.Common.PagedResult<StockMovementResponse>>();
        Assert.Equal(2, ledger.Items.Count);

        var exception = await Assert.ThrowsAsync<InventoryOperationException>(() =>
            PostAsync(Movement(masters, 1m, StockMovementDirection.In, PostedAt.AddMinutes(2))));
        Assert.Equal(InventoryErrorCodes.ArchivedProduct, exception.Code);
    }

    [Fact]
    public async Task Reset_RestoresExactlyOneAuthoritativeAnaDepoSeed()
    {
        await database.ResetApplicationDataAsync();
        await database.ResetApplicationDataAsync();

        await using var dbContext = CreateDbContext();
        var warehouses = await dbContext.Warehouses.AsNoTracking()
            .Where(warehouse => warehouse.Id == Warehouse.DefaultId)
            .ToListAsync(TestContext.Current.CancellationToken);
        var warehouse = Assert.Single(warehouses);
        Assert.Equal(Warehouse.DefaultCode, warehouse.Code);
        Assert.Equal(Warehouse.DefaultName, warehouse.Name);
    }

    private async Task<Exception?> TryPostAsync(Masters masters, decimal quantity, DateTime postedAt)
    {
        try
        {
            await PostAsync(Movement(masters, quantity, StockMovementDirection.Out, postedAt));
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    private async Task<Exception?> TryPostAsync(StockMovement movement)
    {
        try
        {
            await PostAsync(movement);
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    private async Task InsertRawMovementAsync(Masters masters, Guid productId, decimal signedQuantity)
    {
        await using var dbContext = CreateDbContext();
        await dbContext.Database.ExecuteSqlInterpolatedAsync($$"""
            INSERT INTO "StockMovements"
                ("Id", "ProductId", "UnitOfMeasureId", "WarehouseId", "SignedQuantity",
                 "Kind", "SourceType", "SourceDocumentId", "SourceLineId", "SourceLeg",
                 "DocumentDate", "PostedAtUtc", "CreatedAtUtc", "ReversalOfStockMovementId")
            VALUES
                ({{Guid.CreateVersion7()}}, {{productId}}, {{masters.Unit.Id}}, {{masters.Warehouse.Id}}, {{signedQuantity}},
                 'CountAdjustment', 'Adjustment', {{Guid.CreateVersion7()}}, {{Guid.CreateVersion7()}}, 'Primary',
                 {{DateOnly.FromDateTime(PostedAt)}}, {{PostedAt}}, {{PostedAt}}, NULL)
            """, TestContext.Current.CancellationToken);
    }

    private async Task<Masters> CreateMastersAsync(string suffix, int quantityScale)
    {
        await using var dbContext = CreateDbContext();
        var unit = UnitOfMeasure.Create(
            new UnitOfMeasureDetails($"U-{suffix}", $"Unit {suffix}", quantityScale), PostedAt);
        var product = Product.Create(
            new ProductDetails($"P-{suffix}", $"Product {suffix}", unit.Id), PostedAt);
        var warehouse = Warehouse.Create(
            new WarehouseDetails($"W-{suffix}", $"Warehouse {suffix}"), PostedAt);
        dbContext.AddRange(unit, product, warehouse);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);
        return new(product, unit, warehouse);
    }

    private async Task PostAsync(params StockMovement[] movements)
    {
        await using var scope = new TestRepositoryScope(database.ConnectionString);
        await scope.Repository.PostAsync(
            movements, cancellationToken: TestContext.Current.CancellationToken);
    }

    private static StockMovement Movement(
        Masters masters,
        decimal quantity,
        StockMovementDirection direction,
        DateTime postedAt,
        DateOnly? documentDate = null,
        Guid? sourceDocumentId = null,
        Guid? sourceLineId = null) =>
        StockMovement.Create(
            Guid.CreateVersion7(), masters.Product, masters.Unit, masters.Warehouse,
            quantity, direction, StockMovementKind.CountAdjustment,
            StockMovementSourceType.Adjustment,
            sourceDocumentId ?? Guid.CreateVersion7(), sourceLineId ?? Guid.CreateVersion7(),
            StockMovementSourceLeg.Primary, documentDate ?? DateOnly.FromDateTime(postedAt), postedAt);

    private static StockMovement Reversal(StockMovement original, DateTime postedAt) =>
        StockMovement.CreateReversal(
            Guid.CreateVersion7(), original, StockMovementSourceType.Adjustment,
            Guid.CreateVersion7(), Guid.CreateVersion7(), StockMovementSourceLeg.Primary,
            DateOnly.FromDateTime(postedAt), postedAt);

    private ConstructionErpDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<ConstructionErpDbContext>()
            .UseNpgsql(database.ConnectionString)
            .Options);

    private sealed record Masters(Product Product, UnitOfMeasure Unit, Warehouse Warehouse);

    private sealed class TestRepositoryScope : IAsyncDisposable
    {
        private readonly ApiFactory _factory;
        private readonly IServiceScope _scope;

        public TestRepositoryScope(string connectionString)
        {
            _factory = new ApiFactory(connectionString);
            _scope = _factory.Services.CreateScope();
            Repository = _scope.ServiceProvider.GetRequiredService<IStockMovementRepository>();
        }

        public IStockMovementRepository Repository { get; }

        public async ValueTask DisposeAsync()
        {
            _scope.Dispose();
            await _factory.DisposeAsync();
        }
    }
}
