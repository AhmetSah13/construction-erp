using System.Net;
using ConstructionERP.Application.Common;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Domain.Inventory;
using ConstructionERP.Infrastructure.Persistence;
using ConstructionERP.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ConstructionERP.IntegrationTests;

[Collection(ApiCollectionDefinition.Name)]
public sealed class StockDocumentEndpointTests(PostgresDatabaseFixture database) : IAsyncLifetime
{
    private static readonly DateTime UtcNow = new(2026, 8, 2, 12, 0, 0, DateTimeKind.Utc);

    public async ValueTask InitializeAsync() => await database.ResetApplicationDataAsync();
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData("GET", "/api/inventory/opening-stock-documents")]
    [InlineData("POST", "/api/inventory/opening-stock-documents")]
    [InlineData("GET", "/api/inventory/adjustments")]
    [InlineData("POST", "/api/inventory/adjustments")]
    public async Task EveryEndpoint_RejectsUnauthenticatedRequests(string method, string path)
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        using var response = method == "GET"
            ? await client.GetAsync(path, TestContext.Current.CancellationToken)
            : await client.PostJsonAsync(path, Request(Guid.CreateVersion7(), Guid.CreateVersion7()));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task OpeningStock_PostsMultiLineDocumentAtomically()
    {
        var first = await CreateMastersAsync("OPEN-A", 2);
        var second = await CreateMastersAsync("OPEN-B", 2);
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var document = await CreateAsync(client, "/api/inventory/opening-stock-documents",
            Request(first.Product.Id, first.Warehouse.Id) with
            {
                ReasonCode = StockAdjustmentReasonCode.OpeningBalance,
                Lines =
                [
                    // Opening stock always states its cost: it is a new inbound, so nothing has
                    // to be invented for it later (ADR-011 INV-06 section 4).
                    new(first.Product.Id, first.Warehouse.Id, 3.5m, StockMovementDirection.In, 20m),
                    new(second.Product.Id, second.Warehouse.Id, 4.25m, StockMovementDirection.In, 8m),
                ],
            });

        using var post = await client.PostEmptyAsync(
            $"/api/inventory/opening-stock-documents/{document.Id}/post");
        post.EnsureSuccessStatusCode();

        await using var dbContext = CreateDbContext();
        var persisted = await dbContext.StockDocuments.AsNoTracking()
            .SingleAsync(item => item.Id == document.Id, TestContext.Current.CancellationToken);
        Assert.Equal(StockDocumentStatus.Posted, persisted.Status);
        Assert.Equal(2, await dbContext.StockMovements.CountAsync(
            movement => movement.SourceDocumentId == document.Id,
            TestContext.Current.CancellationToken));
        Assert.Equal(7.75m, await dbContext.StockMovements
            .Where(movement => movement.SourceDocumentId == document.Id)
            .SumAsync(movement => movement.SignedQuantity, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task NegativeAdjustment_RejectedWithoutLifecycleOrPartialMovement()
    {
        var masters = await CreateMastersAsync("NEG-ADJ", 0);
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var document = await CreateAsync(client, "/api/inventory/adjustments",
            Request(masters.Product.Id, masters.Warehouse.Id) with
            {
                ReasonCode = StockAdjustmentReasonCode.Loss,
                Lines = [new(masters.Product.Id, masters.Warehouse.Id, 1m, StockMovementDirection.Out)],
            });

        using var post = await client.PostEmptyAsync($"/api/inventory/adjustments/{document.Id}/post");

        Assert.Equal(HttpStatusCode.Conflict, post.StatusCode);
        Assert.Equal(InventoryErrorCodes.InsufficientStock, (await post.ReadProblemAsync()).Code);

        await using var dbContext = CreateDbContext();
        Assert.Equal(StockDocumentStatus.Draft, (await dbContext.StockDocuments.AsNoTracking()
            .SingleAsync(item => item.Id == document.Id, TestContext.Current.CancellationToken)).Status);
        Assert.Equal(0, await dbContext.StockMovements.CountAsync(
            movement => movement.SourceDocumentId == document.Id,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Adjustment_ReversalRestoresStockAndCannotBeRepeated()
    {
        var masters = await CreateMastersAsync("REV-ADJ", 0);
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var inbound = await CreateAsync(client, "/api/inventory/adjustments",
            Request(masters.Product.Id, masters.Warehouse.Id) with
            {
                ReasonCode = StockAdjustmentReasonCode.FoundStock,
                Lines = [new(masters.Product.Id, masters.Warehouse.Id, 6m, StockMovementDirection.In)],
            });
        using (var post = await client.PostEmptyAsync($"/api/inventory/adjustments/{inbound.Id}/post"))
        {
            post.EnsureSuccessStatusCode();
        }

        using var reverse = await client.PostEmptyAsync($"/api/inventory/adjustments/{inbound.Id}/reverse");
        reverse.EnsureSuccessStatusCode();
        using var repeatReverse = await client.PostEmptyAsync($"/api/inventory/adjustments/{inbound.Id}/reverse");

        Assert.Equal(HttpStatusCode.Conflict, repeatReverse.StatusCode);

        await using var dbContext = CreateDbContext();
        Assert.Equal(0m, await dbContext.StockMovements
            .Where(movement => movement.ProductId == masters.Product.Id
                               && movement.WarehouseId == masters.Warehouse.Id)
            .SumAsync(movement => movement.SignedQuantity, TestContext.Current.CancellationToken));
        Assert.Equal(1, await dbContext.StockMovements.CountAsync(
            movement => movement.ReversalOfStockMovementId != null,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task PostgreSql_RejectsDuplicatePostedLineSource()
    {
        var masters = await CreateMastersAsync("DUP-SOURCE", 0);
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var document = await CreateAsync(client, "/api/inventory/adjustments",
            Request(masters.Product.Id, masters.Warehouse.Id) with
            {
                ReasonCode = StockAdjustmentReasonCode.FoundStock,
                Lines = [new(masters.Product.Id, masters.Warehouse.Id, 2m, StockMovementDirection.In)],
            });
        using (var post = await client.PostEmptyAsync($"/api/inventory/adjustments/{document.Id}/post"))
        {
            post.EnsureSuccessStatusCode();
        }

        await using var dbContext = CreateDbContext();
        var original = await dbContext.StockMovements.AsNoTracking()
            .SingleAsync(TestContext.Current.CancellationToken);
        dbContext.StockMovements.Add(StockMovement.Create(
            Guid.CreateVersion7(),
            masters.Product,
            masters.Unit,
            masters.Warehouse,
            1m,
            StockMovementDirection.In,
            StockMovementKind.CountAdjustment,
            StockMovementSourceType.Adjustment,
            original.SourceDocumentId,
            original.SourceLineId,
            original.SourceLeg,
            DateOnly.FromDateTime(UtcNow),
            UtcNow));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() =>
            dbContext.SaveChangesAsync(TestContext.Current.CancellationToken));
        Assert.Equal(PostgresErrorCodes.UniqueViolation,
            Assert.IsType<PostgresException>(exception.InnerException).SqlState);
    }

    [Fact]
    public async Task DraftDocument_BlocksProductAndWarehouseArchive()
    {
        var masters = await CreateMastersAsync("OPEN-DRAFT", 0);
        var extraWarehouse = Warehouse.Create(
            new WarehouseDetails("EXTRA", "Extra warehouse"), UtcNow);
        await using (var dbContext = CreateDbContext())
        {
            dbContext.Warehouses.Add(extraWarehouse);
            await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        await CreateAsync(client, "/api/inventory/opening-stock-documents",
            Request(masters.Product.Id, masters.Warehouse.Id) with
            {
                ReasonCode = StockAdjustmentReasonCode.OpeningBalance,
                Lines =
                [
                    new(masters.Product.Id, masters.Warehouse.Id, 1m, StockMovementDirection.In, 5m),
                ],
            });

        using var productArchive = await client.PostEmptyAsync(
            $"/api/inventory/products/{masters.Product.Id}/archive");
        using var warehouseArchive = await client.PostEmptyAsync(
            $"/api/inventory/warehouses/{masters.Warehouse.Id}/archive");

        Assert.Equal(HttpStatusCode.Conflict, productArchive.StatusCode);
        Assert.Equal(InventoryErrorCodes.OpenStockDocument,
            (await productArchive.ReadProblemAsync()).Code);
        Assert.Equal(HttpStatusCode.Conflict, warehouseArchive.StatusCode);
        Assert.Equal(InventoryErrorCodes.OpenStockDocument,
            (await warehouseArchive.ReadProblemAsync()).Code);
    }

    [Fact]
    public async Task ArchivedMasters_RemainVisibleOnHistoricalDocument()
    {
        var masters = await CreateMastersAsync("HISTORY-DOC", 0);
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var document = await CreateAsync(client, "/api/inventory/adjustments",
            Request(masters.Product.Id, masters.Warehouse.Id) with
            {
                ReasonCode = StockAdjustmentReasonCode.FoundStock,
                Lines = [new(masters.Product.Id, masters.Warehouse.Id, 5m, StockMovementDirection.In)],
            });
        using (var post = await client.PostEmptyAsync($"/api/inventory/adjustments/{document.Id}/post"))
        {
            post.EnsureSuccessStatusCode();
        }
        using (var reverse = await client.PostEmptyAsync($"/api/inventory/adjustments/{document.Id}/reverse"))
        {
            reverse.EnsureSuccessStatusCode();
        }

        using (var productArchive = await client.PostEmptyAsync($"/api/inventory/products/{masters.Product.Id}/archive"))
        {
            productArchive.EnsureSuccessStatusCode();
        }
        using (var warehouseArchive = await client.PostEmptyAsync($"/api/inventory/warehouses/{masters.Warehouse.Id}/archive"))
        {
            warehouseArchive.EnsureSuccessStatusCode();
        }

        using var response = await client.GetAsync(
            $"/api/inventory/adjustments/{document.Id}",
            TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        var historical = await response.ReadAsync<StockDocumentResponse>();

        var line = Assert.Single(historical.Lines);
        Assert.Equal(masters.Product.Code, line.ProductCode);
        Assert.Equal(masters.Warehouse.Code, line.WarehouseCode);
    }

    private static StockDocumentWriteRequest Request(Guid productId, Guid warehouseId) =>
        new(
            new DateOnly(2026, 8, 1),
            StockAdjustmentReasonCode.Correction,
            "Operator note for stock document.",
            [new(productId, warehouseId, 1m, StockMovementDirection.In)]);

    private static async Task<StockDocumentResponse> CreateAsync(
        HttpClient client,
        string path,
        StockDocumentWriteRequest request)
    {
        using var response = await client.PostJsonAsync(path, request);
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<StockDocumentResponse>();
    }

    private async Task<Masters> CreateMastersAsync(string suffix, int quantityScale)
    {
        await using var dbContext = CreateDbContext();
        var unit = UnitOfMeasure.Create(
            new UnitOfMeasureDetails($"U-{suffix}", $"Unit {suffix}", quantityScale), UtcNow);
        var product = Product.Create(
            new ProductDetails($"P-{suffix}", $"Product {suffix}", unit.Id), UtcNow);
        var warehouse = Warehouse.Create(
            new WarehouseDetails($"W-{suffix}", $"Warehouse {suffix}"), UtcNow);
        dbContext.AddRange(unit, product, warehouse);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);
        return new(product, unit, warehouse);
    }

    private ConstructionErpDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<ConstructionErpDbContext>()
            .UseNpgsql(database.ConnectionString)
            .Options);

    private sealed record Masters(Product Product, UnitOfMeasure Unit, Warehouse Warehouse);
}
