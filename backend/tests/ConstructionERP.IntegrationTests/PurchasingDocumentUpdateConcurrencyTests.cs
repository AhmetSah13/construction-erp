using System.Net;
using ConstructionERP.Application.Finance;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Application.Parties;
using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Inventory;
using ConstructionERP.Domain.Parties;
using ConstructionERP.Infrastructure.Persistence;
using ConstructionERP.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ConstructionERP.IntegrationTests;

/// <summary>
/// Draft update versus post races for both purchasing documents.
/// </summary>
/// <remarks>
/// Each test takes the document's row lock from the test itself, releases the two contending
/// requests into the PostgreSQL wait queue in a known order, and only then lets go. Ordering
/// comes from the lock queue, so these tests do not depend on how fast either request runs.
/// </remarks>
[Collection(ApiCollectionDefinition.Name)]
public sealed class PurchasingDocumentUpdateConcurrencyTests(PostgresDatabaseFixture database)
    : IAsyncLifetime
{
    private static readonly DateTime UtcNow = new(2026, 8, 2, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly OperationDate = new(2026, 8, 1);

    public async ValueTask InitializeAsync() => await database.ResetApplicationDataAsync();
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task GoodsReceiptPost_WinningTheLock_MakesTheWaitingUpdateConflict()
    {
        using var context = await CreateDraftReceiptContextAsync("GR-POST-WINS", 5m, 100m);
        using var postClient = await context.Factory.CreateAdministratorClientAsync();
        using var putClient = await context.Factory.CreateAdministratorClientAsync();
        await using var barrier = await RowLockBarrier.HoldAsync(
            database.ConnectionString, "GoodsReceipts", context.Receipt.Id);

        var post = postClient.PostEmptyAsync(
            $"/api/inventory/goods-receipts/{context.Receipt.Id}/post");
        await barrier.WaitUntilBlockedAsync(1);

        // Queued behind the post while the receipt is still Draft on disk, so the update takes
        // the unlocked fast path and only learns the truth once it holds the row lock.
        var put = putClient.PutJsonAsync(
            $"/api/inventory/goods-receipts/{context.Receipt.Id}",
            ReceiptRequest(context.Supplier.Id, context.Masters, 9m, 100m));
        await barrier.WaitUntilBlockedAsync(2);

        await barrier.ReleaseAsync();
        using var postResponse = await post;
        using var putResponse = await put;

        postResponse.EnsureSuccessStatusCode();
        Assert.Equal(
            PurchasingDocumentStatus.Posted,
            (await postResponse.ReadAsync<GoodsReceiptResponse>()).Status);
        Assert.Equal(HttpStatusCode.Conflict, putResponse.StatusCode);
        Assert.Equal(
            InventoryErrorCodes.InvalidLifecycle, (await putResponse.ReadProblemAsync()).Code);

        await using var db = CreateDbContext();
        var receipt = await db.GoodsReceipts.AsNoTracking().Include(item => item.Lines)
            .SingleAsync(item => item.Id == context.Receipt.Id, TestContext.Current.CancellationToken);
        Assert.Equal(PurchasingDocumentStatus.Posted, receipt.Status);
        Assert.Equal(5m, Assert.Single(receipt.Lines).Quantity);
        Assert.Equal(500m, await db.Expenses.AsNoTracking()
            .Where(expense => expense.Id == receipt.ExpenseId)
            .Select(expense => expense.Amount)
            .SingleAsync(TestContext.Current.CancellationToken));
        Assert.Equal(5m, await db.StockMovements.AsNoTracking()
            .Where(movement => movement.SourceDocumentId == receipt.Id)
            .SumAsync(movement => movement.SignedQuantity, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task GoodsReceiptUpdate_WinningTheLock_MakesTheWaitingPostUseTheUpdatedLines()
    {
        using var context = await CreateDraftReceiptContextAsync("GR-PUT-WINS", 5m, 100m);
        using var putClient = await context.Factory.CreateAdministratorClientAsync();
        using var postClient = await context.Factory.CreateAdministratorClientAsync();
        await using var barrier = await RowLockBarrier.HoldAsync(
            database.ConnectionString, "GoodsReceipts", context.Receipt.Id);

        var put = putClient.PutJsonAsync(
            $"/api/inventory/goods-receipts/{context.Receipt.Id}",
            ReceiptRequest(context.Supplier.Id, context.Masters, 9m, 100m));
        await barrier.WaitUntilBlockedAsync(1);

        var post = postClient.PostEmptyAsync(
            $"/api/inventory/goods-receipts/{context.Receipt.Id}/post");
        await barrier.WaitUntilBlockedAsync(2);

        await barrier.ReleaseAsync();
        using var putResponse = await put;
        using var postResponse = await post;

        putResponse.EnsureSuccessStatusCode();
        Assert.Equal(9m, Assert.Single((await putResponse.ReadAsync<GoodsReceiptResponse>()).Lines).Quantity);
        postResponse.EnsureSuccessStatusCode();
        var posted = await postResponse.ReadAsync<GoodsReceiptResponse>();
        Assert.Equal(PurchasingDocumentStatus.Posted, posted.Status);
        Assert.Equal(900m, posted.TotalAmount);

        // The post ran on the lines the update committed, not on the snapshot it read first.
        await using var db = CreateDbContext();
        Assert.Equal(9m, await db.StockMovements.AsNoTracking()
            .Where(movement => movement.SourceDocumentId == posted.Id)
            .SumAsync(movement => movement.SignedQuantity, TestContext.Current.CancellationToken));
        Assert.Equal(1, await db.StockMovements.CountAsync(
            movement => movement.SourceDocumentId == posted.Id,
            TestContext.Current.CancellationToken));
        Assert.Equal(900m, await db.Expenses.AsNoTracking()
            .Where(expense => expense.Id == posted.ExpenseId)
            .Select(expense => expense.Amount)
            .SingleAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SupplierReturnPost_WinningTheLock_MakesTheWaitingUpdateConflict()
    {
        using var context = await CreateDraftReceiptContextAsync("SR-POST-WINS", 10m, 40m);
        await PostReceiptAsync(context);
        var draftReturn = await CreateReturnAsync(context, 2m);
        using var postClient = await context.Factory.CreateAdministratorClientAsync();
        using var putClient = await context.Factory.CreateAdministratorClientAsync();
        await using var barrier = await RowLockBarrier.HoldAsync(
            database.ConnectionString, "SupplierReturns", draftReturn.Id);

        var post = postClient.PostEmptyAsync(
            $"/api/inventory/supplier-returns/{draftReturn.Id}/post");
        await barrier.WaitUntilBlockedAsync(1);

        var put = putClient.PutJsonAsync(
            $"/api/inventory/supplier-returns/{draftReturn.Id}",
            ReturnRequest(context, 5m));
        await barrier.WaitUntilBlockedAsync(2);

        await barrier.ReleaseAsync();
        using var postResponse = await post;
        using var putResponse = await put;

        postResponse.EnsureSuccessStatusCode();
        Assert.Equal(
            PurchasingDocumentStatus.Posted,
            (await postResponse.ReadAsync<SupplierReturnResponse>()).Status);
        Assert.Equal(HttpStatusCode.Conflict, putResponse.StatusCode);
        Assert.Equal(
            InventoryErrorCodes.InvalidLifecycle, (await putResponse.ReadProblemAsync()).Code);

        await using var db = CreateDbContext();
        var supplierReturn = await db.SupplierReturns.AsNoTracking().Include(item => item.Lines)
            .SingleAsync(item => item.Id == draftReturn.Id, TestContext.Current.CancellationToken);
        Assert.Equal(PurchasingDocumentStatus.Posted, supplierReturn.Status);
        Assert.Equal(2m, Assert.Single(supplierReturn.Lines).Quantity);
        Assert.Equal(-2m, await db.StockMovements.AsNoTracking()
            .Where(movement => movement.SourceDocumentId == draftReturn.Id)
            .SumAsync(movement => movement.SignedQuantity, TestContext.Current.CancellationToken));
        Assert.Equal(-80m, await db.FinancialMovements.AsNoTracking()
            .Where(movement => movement.SupplierReturnId == draftReturn.Id)
            .SumAsync(movement => movement.SignedAmount, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SupplierReturnUpdate_WinningTheLock_MakesTheWaitingPostUseTheUpdatedLines()
    {
        using var context = await CreateDraftReceiptContextAsync("SR-PUT-WINS", 10m, 40m);
        await PostReceiptAsync(context);
        var draftReturn = await CreateReturnAsync(context, 2m);
        using var putClient = await context.Factory.CreateAdministratorClientAsync();
        using var postClient = await context.Factory.CreateAdministratorClientAsync();
        await using var barrier = await RowLockBarrier.HoldAsync(
            database.ConnectionString, "SupplierReturns", draftReturn.Id);

        var put = putClient.PutJsonAsync(
            $"/api/inventory/supplier-returns/{draftReturn.Id}",
            ReturnRequest(context, 5m));
        await barrier.WaitUntilBlockedAsync(1);

        var post = postClient.PostEmptyAsync(
            $"/api/inventory/supplier-returns/{draftReturn.Id}/post");
        await barrier.WaitUntilBlockedAsync(2);

        await barrier.ReleaseAsync();
        using var putResponse = await put;
        using var postResponse = await post;

        putResponse.EnsureSuccessStatusCode();
        Assert.Equal(5m, Assert.Single((await putResponse.ReadAsync<SupplierReturnResponse>()).Lines).Quantity);
        postResponse.EnsureSuccessStatusCode();
        var posted = await postResponse.ReadAsync<SupplierReturnResponse>();
        Assert.Equal(PurchasingDocumentStatus.Posted, posted.Status);
        Assert.Equal(200m, posted.TotalAmount);

        // Stock and the payable credit both follow the updated line, and exactly one of each.
        await using var db = CreateDbContext();
        Assert.Equal(-5m, await db.StockMovements.AsNoTracking()
            .Where(movement => movement.SourceDocumentId == posted.Id)
            .SumAsync(movement => movement.SignedQuantity, TestContext.Current.CancellationToken));
        Assert.Equal(1, await db.StockMovements.CountAsync(
            movement => movement.SourceDocumentId == posted.Id,
            TestContext.Current.CancellationToken));
        Assert.Equal(-200m, await db.FinancialMovements.AsNoTracking()
            .Where(movement => movement.SupplierReturnId == posted.Id)
            .SumAsync(movement => movement.SignedAmount, TestContext.Current.CancellationToken));
    }

    private static GoodsReceiptWriteRequest ReceiptRequest(
        Guid supplierId,
        Masters masters,
        decimal quantity,
        decimal unitPrice) =>
        new(
            supplierId, masters.Warehouse.Id, OperationDate, Currencies.Try,
            "INV-001", "DSP-001", "PO-001", "Update-versus-post race",
            [new(masters.Product.Id, quantity, unitPrice)]);

    private static SupplierReturnWriteRequest ReturnRequest(
        ReceiptContext context,
        decimal quantity) =>
        new(
            context.Receipt.Id, OperationDate, "RET-001", "Update-versus-post race",
            [new(context.Receipt.Lines[0].Id, quantity)]);

    private static async Task PostReceiptAsync(ReceiptContext context)
    {
        using var post = await context.Client.PostEmptyAsync(
            $"/api/inventory/goods-receipts/{context.Receipt.Id}/post");
        post.EnsureSuccessStatusCode();
    }

    private static async Task<SupplierReturnResponse> CreateReturnAsync(
        ReceiptContext context,
        decimal quantity)
    {
        using var response = await context.Client.PostJsonAsync(
            "/api/inventory/supplier-returns", ReturnRequest(context, quantity));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<SupplierReturnResponse>();
    }

    private async Task<ReceiptContext> CreateDraftReceiptContextAsync(
        string suffix,
        decimal quantity,
        decimal unitPrice)
    {
        var masters = await CreateMastersAsync(suffix);
        var factory = new ApiFactory(database.ConnectionString);
        var client = await factory.CreateAdministratorClientAsync();
        var supplier = await CreateSupplierAsync(client);

        using var create = await client.PostJsonAsync(
            "/api/inventory/goods-receipts",
            ReceiptRequest(supplier.Id, masters, quantity, unitPrice));
        create.EnsureSuccessStatusCode();

        return new(factory, client, supplier, masters, await create.ReadAsync<GoodsReceiptResponse>());
    }

    private async Task<Masters> CreateMastersAsync(string suffix)
    {
        await using var db = CreateDbContext();
        var unit = UnitOfMeasure.Create(
            new UnitOfMeasureDetails($"U-{suffix}", $"Unit {suffix}", 3), UtcNow);
        var product = Product.Create(
            new ProductDetails($"P-{suffix}", $"Product {suffix}", unit.Id), UtcNow);
        var warehouse = Warehouse.Create(
            new WarehouseDetails($"W-{suffix}", $"Warehouse {suffix}"), UtcNow);
        db.AddRange(unit, product, warehouse);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return new(product, unit, warehouse);
    }

    private static async Task<PartyResponse> CreateSupplierAsync(HttpClient client)
    {
        using var response = await client.PostJsonAsync(
            "/api/parties",
            new PartyWriteRequest(
                $"Supplier {Guid.NewGuid():N}"[..28], PartyKind.Organization, [PartyRole.Supplier]));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<PartyResponse>();
    }

    private ConstructionErpDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<ConstructionErpDbContext>()
            .UseNpgsql(database.ConnectionString)
            .Options);

    private sealed record Masters(Product Product, UnitOfMeasure Unit, Warehouse Warehouse);

    private sealed record ReceiptContext(
        ApiFactory Factory,
        HttpClient Client,
        PartyResponse Supplier,
        Masters Masters,
        GoodsReceiptResponse Receipt) : IDisposable
    {
        public void Dispose()
        {
            Client.Dispose();
            Factory.Dispose();
        }
    }
}
