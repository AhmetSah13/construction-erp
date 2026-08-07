using System.Net;
using ConstructionERP.Application.Finance;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Application.Parties;
using ConstructionERP.Application.Projects;
using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Inventory;
using ConstructionERP.Domain.Parties;
using ConstructionERP.Domain.Projects;
using ConstructionERP.Infrastructure.Persistence;
using ConstructionERP.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ConstructionERP.IntegrationTests;

/// <summary>
/// INV-07: material sale and customer return posting/reversal against real PostgreSQL — cash,
/// credit and mixed terms, the receivable/collection Finance effect, and the credit-only
/// return-refund decision gate (ADR-011 INV-07).
/// </summary>
[Collection(ApiCollectionDefinition.Name)]
public sealed class MaterialSaleCustomerReturnWorkflowIntegrationTests(PostgresDatabaseFixture database)
    : IAsyncLifetime
{
    private static readonly DateTime UtcNow = new(2026, 8, 7, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly OperationDate = new(2026, 8, 7);

    public async ValueTask InitializeAsync() => await database.ResetApplicationDataAsync();
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Post_IsRejected_BeforeValuationCutover()
    {
        var masters = await CreateMastersAsync("GATE");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        await PostOpeningStockAsync(client, masters, 10m);
        var customer = await CreateCustomerAsync(client);

        var draft = await CreateSaleDraftAsync(client, customer, masters, quantity: 2m, unitPrice: 100m);
        using var post = await client.PostEmptyAsync($"/api/inventory/material-sales/{draft.Id}/post");

        Assert.Equal(HttpStatusCode.Conflict, post.StatusCode);
        Assert.Equal(InventoryErrorCodes.ValuationNotActivated, (await post.ReadProblemAsync()).Code);
    }

    [Fact]
    public async Task CreditSale_PostsStockAndReceivable_WithNoCollection()
    {
        var masters = await CreateMastersAsync("CREDIT");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        await PostOpeningStockAsync(client, masters, 10m);
        await PostValuationOpeningAsync(client, masters, unitCost: 10m); // Value = 100.
        var customer = await CreateCustomerAsync(client);

        using var post = await PostSaleAsync(client, customer, masters, quantity: 3m, unitPrice: 50m);
        post.EnsureSuccessStatusCode();
        var sale = await post.ReadAsync<MaterialSaleResponse>();

        Assert.Equal(150m, sale.TotalAmount);
        Assert.Equal(0m, sale.CashAmount);
        Assert.Equal(150m, sale.CreditAmount);
        Assert.NotNull(sale.CustomerReceivableId);
        Assert.Null(sale.CustomerCollectionId);
        Assert.Equal(10m, Assert.Single(sale.Lines).UnitCost);
        Assert.Equal(30m, sale.TotalCost);

        await using var db = CreateDbContext();
        Assert.Equal(7m, await OnHandQuantityAsync(db, masters));
        Assert.Equal(70m, await OnHandValueAsync(db, masters));

        var receivable = await db.CustomerReceivables.AsNoTracking().SingleAsync(
            item => item.Id == sale.CustomerReceivableId, TestContext.Current.CancellationToken);
        Assert.Equal(150m, receivable.Amount);
        Assert.True(receivable.IsInventoryOwned);

        Assert.Equal(0, await db.CustomerCollections.CountAsync(
            item => item.CustomerReceivableId == receivable.Id, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CashSale_PostsAnImmediateCollectionThatReconcilesExactlyToTheTotal()
    {
        var masters = await CreateMastersAsync("CASH");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        await PostOpeningStockAsync(client, masters, 10m);
        await PostValuationOpeningAsync(client, masters, unitCost: 10m);
        var customer = await CreateCustomerAsync(client);
        var account = await CreateAccountAsync(client);

        using var post = await PostSaleAsync(
            client, customer, masters, quantity: 2m, unitPrice: 100m, cashAmount: 200m, account: account);
        post.EnsureSuccessStatusCode();
        var sale = await post.ReadAsync<MaterialSaleResponse>();

        Assert.Equal(200m, sale.TotalAmount);
        Assert.Equal(200m, sale.CashAmount);
        Assert.Equal(0m, sale.CreditAmount);
        Assert.NotNull(sale.CustomerCollectionId);

        await using var db = CreateDbContext();
        var movements = await db.FinancialMovements.AsNoTracking()
            .Where(movement => movement.CustomerReceivableId == sale.CustomerReceivableId)
            .ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, movements.Count);
        Assert.Contains(movements, m => m.Kind == FinancialMovementKind.CustomerReceivable && m.SignedAmount == 200m);
        Assert.Contains(movements, m => m.Kind == FinancialMovementKind.CustomerCollectionSettlement && m.SignedAmount == -200m);
        // Fully settled at post time: net receivable position is zero.
        Assert.Equal(0m, movements.Sum(m => m.SignedAmount));
    }

    [Fact]
    public async Task MixedSale_SplitsCashAndCreditThatSumExactlyToTheTotal()
    {
        var masters = await CreateMastersAsync("MIXED");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        await PostOpeningStockAsync(client, masters, 10m);
        await PostValuationOpeningAsync(client, masters, unitCost: 10m);
        var customer = await CreateCustomerAsync(client);
        var account = await CreateAccountAsync(client);

        using var post = await PostSaleAsync(
            client, customer, masters, quantity: 4m, unitPrice: 75m, cashAmount: 100m, account: account);
        post.EnsureSuccessStatusCode();
        var sale = await post.ReadAsync<MaterialSaleResponse>();

        Assert.Equal(300m, sale.TotalAmount);
        Assert.Equal(100m, sale.CashAmount);
        Assert.Equal(200m, sale.CreditAmount);
        Assert.Equal(sale.TotalAmount, sale.CashAmount + sale.CreditAmount);

        await using var db = CreateDbContext();
        var outstanding = await db.FinancialMovements.AsNoTracking()
            .Where(movement => movement.CustomerReceivableId == sale.CustomerReceivableId)
            .SumAsync(movement => movement.SignedAmount, TestContext.Current.CancellationToken);
        Assert.Equal(200m, outstanding);
    }

    [Fact]
    public async Task Post_RollsBackTheWholeDocumentWhenStockIsInsufficient()
    {
        var masters = await CreateMastersAsync("STOCKOUT");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        await PostOpeningStockAsync(client, masters, 3m);
        await PostValuationOpeningAsync(client, masters, unitCost: 10m);
        var customer = await CreateCustomerAsync(client);

        var draft = await CreateSaleDraftAsync(client, customer, masters, quantity: 4m, unitPrice: 10m);
        using var post = await client.PostEmptyAsync($"/api/inventory/material-sales/{draft.Id}/post");

        Assert.Equal(HttpStatusCode.Conflict, post.StatusCode);
        Assert.Equal(InventoryErrorCodes.InsufficientStock, (await post.ReadProblemAsync()).Code);

        await using var db = CreateDbContext();
        Assert.Equal(0, await db.CustomerReceivables.CountAsync(
            item => item.SourceDocumentId == draft.Id, TestContext.Current.CancellationToken));
        Assert.Equal(3m, await OnHandQuantityAsync(db, masters));
    }

    [Fact]
    public async Task ConcurrentSalePosts_ForTheLastAvailableStock_LetOnlyOneWin()
    {
        var masters = await CreateMastersAsync("RACE");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        await PostOpeningStockAsync(client, masters, 5m);
        await PostValuationOpeningAsync(client, masters, unitCost: 10m);
        var customer = await CreateCustomerAsync(client);

        var first = await CreateSaleDraftAsync(client, customer, masters, quantity: 3m, unitPrice: 10m);
        var second = await CreateSaleDraftAsync(client, customer, masters, quantity: 3m, unitPrice: 10m);
        using var clientA = await factory.CreateAdministratorClientAsync();
        using var clientB = await factory.CreateAdministratorClientAsync();

        var responses = await RaceAsync(
            () => clientA.PostEmptyAsync($"/api/inventory/material-sales/{first.Id}/post"),
            () => clientB.PostEmptyAsync($"/api/inventory/material-sales/{second.Id}/post"));
        using var responseA = responses[0];
        using var responseB = responses[1];

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        var loser = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal(InventoryErrorCodes.InsufficientStock, (await loser.ReadProblemAsync()).Code);

        await using var db = CreateDbContext();
        Assert.Equal(2m, await OnHandQuantityAsync(db, masters));
    }

    [Fact]
    public async Task Reverse_RestoresStockAndCancelsTheReceivableAndCollectionAtomically()
    {
        var masters = await CreateMastersAsync("REVERSE");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        await PostOpeningStockAsync(client, masters, 10m);
        await PostValuationOpeningAsync(client, masters, unitCost: 10m);
        var customer = await CreateCustomerAsync(client);
        var account = await CreateAccountAsync(client);

        using var post = await PostSaleAsync(
            client, customer, masters, quantity: 2m, unitPrice: 100m, cashAmount: 200m, account: account);
        post.EnsureSuccessStatusCode();
        var sale = await post.ReadAsync<MaterialSaleResponse>();

        using var reverse = await client.PostEmptyAsync($"/api/inventory/material-sales/{sale.Id}/reverse");
        reverse.EnsureSuccessStatusCode();
        var reversed = await reverse.ReadAsync<MaterialSaleResponse>();

        Assert.Equal(SalesDocumentStatus.Reversed, reversed.Status);

        await using var db = CreateDbContext();
        Assert.Equal(10m, await OnHandQuantityAsync(db, masters));
        Assert.Equal(100m, await OnHandValueAsync(db, masters));

        // The receivable and collection reversals are new documents in their own right (mirroring
        // Expense's reversal shape): their movements carry the *reversal* row's own identifier,
        // not the original's, so every receivable this sale ever touched must be included.
        var receivableIds = await db.CustomerReceivables.AsNoTracking()
            .Where(item => item.Id == sale.CustomerReceivableId || item.ReversalOfReceivableId == sale.CustomerReceivableId)
            .Select(item => item.Id)
            .ToListAsync(TestContext.Current.CancellationToken);
        var movements = await db.FinancialMovements.AsNoTracking()
            .Where(movement => movement.CustomerReceivableId != null
                               && receivableIds.Contains(movement.CustomerReceivableId!.Value))
            .ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(4, movements.Count); // receivable + collection + their two reversals.
        Assert.Equal(0m, movements.Sum(movement => movement.SignedAmount));
    }

    [Fact]
    public async Task FullReturn_RecoversExactlyThePriceAndTheFrozenCost_EvenAfterAnInterveningPurchase()
    {
        var masters = await CreateMastersAsync("FULLRETURN");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        await PostOpeningStockAsync(client, masters, 10m);
        await PostValuationOpeningAsync(client, masters, unitCost: 10m); // Value = 100.
        var customer = await CreateCustomerAsync(client);

        using var postSale = await PostSaleAsync(client, customer, masters, quantity: 5m, unitPrice: 40m);
        postSale.EnsureSuccessStatusCode();
        var sale = await postSale.ReadAsync<MaterialSaleResponse>();
        var saleLine = Assert.Single(sale.Lines);
        Assert.Equal(50m, saleLine.LineCost); // 5 * moving average 10.
        Assert.Equal(200m, saleLine.LineTotal); // 5 * 40.

        // A purchase in between changes the pair's moving average before the return posts. The
        // return must still recover exactly the original frozen cost, never the new blended one.
        await PostGoodsReceiptAsync(client, masters, quantity: 5m, unitPrice: 100m);

        using var postReturn = await PostReturnAsync(client, sale, saleLine, 5m);
        postReturn.EnsureSuccessStatusCode();
        var customerReturn = await postReturn.ReadAsync<CustomerReturnResponse>();

        Assert.Equal(200m, customerReturn.CreditedTotal);
        Assert.Equal(50m, customerReturn.CreditedCostTotal);

        await using var db = CreateDbContext();
        var returnCredit = await db.FinancialMovements.AsNoTracking().SingleAsync(
            movement => movement.CustomerReturnId == customerReturn.Id,
            TestContext.Current.CancellationToken);
        Assert.Equal(FinancialMovementKind.CustomerReturnCredit, returnCredit.Kind);
        Assert.Equal(-200m, returnCredit.SignedAmount);
    }

    [Fact]
    public async Task Return_CannotExceedTheSoldQuantity()
    {
        var masters = await CreateMastersAsync("EXCEED");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        await PostOpeningStockAsync(client, masters, 10m);
        await PostValuationOpeningAsync(client, masters, unitCost: 10m);
        var customer = await CreateCustomerAsync(client);

        using var postSale = await PostSaleAsync(client, customer, masters, quantity: 3m, unitPrice: 50m);
        postSale.EnsureSuccessStatusCode();
        var sale = await postSale.ReadAsync<MaterialSaleResponse>();
        var saleLine = Assert.Single(sale.Lines);

        var first = await CreateReturnDraftAsync(client, sale, saleLine, 2m);
        var second = await CreateReturnDraftAsync(client, sale, saleLine, 2m);

        using var postFirst = await client.PostEmptyAsync($"/api/inventory/customer-returns/{first.Id}/post");
        postFirst.EnsureSuccessStatusCode();
        using var postSecond = await client.PostEmptyAsync($"/api/inventory/customer-returns/{second.Id}/post");

        Assert.Equal(HttpStatusCode.Conflict, postSecond.StatusCode);
        Assert.Equal(InventoryErrorCodes.ReturnQuantityExceeded, (await postSecond.ReadProblemAsync()).Code);
    }

    [Fact]
    public async Task Return_IsRefusedWhenTheSaleIsAlreadyFullyCollectedInCash()
    {
        // The return-refund decision gate: credit-only, capped at the outstanding receivable. A
        // fully-collected cash sale has zero outstanding, so its return is refused rather than
        // triggering a cash refund — mirroring INV-05C's supplier-side equivalent exactly.
        var masters = await CreateMastersAsync("NOREFUND");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        await PostOpeningStockAsync(client, masters, 10m);
        await PostValuationOpeningAsync(client, masters, unitCost: 10m);
        var customer = await CreateCustomerAsync(client);
        var account = await CreateAccountAsync(client);

        using var postSale = await PostSaleAsync(
            client, customer, masters, quantity: 2m, unitPrice: 50m, cashAmount: 100m, account: account);
        postSale.EnsureSuccessStatusCode();
        var sale = await postSale.ReadAsync<MaterialSaleResponse>();
        var saleLine = Assert.Single(sale.Lines);

        using var postReturn = await PostReturnAsync(client, sale, saleLine, 2m);

        Assert.Equal(HttpStatusCode.Conflict, postReturn.StatusCode);
        Assert.Equal(InventoryErrorCodes.InsufficientReceivable, (await postReturn.ReadProblemAsync()).Code);
    }

    [Fact]
    public async Task Sale_CannotBeReversedWhileAnActivePostedReturnReferencesIt()
    {
        var masters = await CreateMastersAsync("ACTIVERETURN");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        await PostOpeningStockAsync(client, masters, 10m);
        await PostValuationOpeningAsync(client, masters, unitCost: 10m);
        var customer = await CreateCustomerAsync(client);

        using var postSale = await PostSaleAsync(client, customer, masters, quantity: 5m, unitPrice: 40m);
        postSale.EnsureSuccessStatusCode();
        var sale = await postSale.ReadAsync<MaterialSaleResponse>();
        var saleLine = Assert.Single(sale.Lines);

        using var postReturn = await PostReturnAsync(client, sale, saleLine, 2m);
        postReturn.EnsureSuccessStatusCode();

        using var reverseSale = await client.PostEmptyAsync($"/api/inventory/material-sales/{sale.Id}/reverse");

        Assert.Equal(HttpStatusCode.Conflict, reverseSale.StatusCode);
        Assert.Equal(InventoryErrorCodes.ActiveCustomerReturn, (await reverseSale.ReadProblemAsync()).Code);
    }

    [Fact]
    public async Task Sale_CannotBeReversedWhileAForeignCollectionStillTargetsItsReceivable()
    {
        var masters = await CreateMastersAsync("FOREIGNCOLLECTION");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        await PostOpeningStockAsync(client, masters, 10m);
        await PostValuationOpeningAsync(client, masters, unitCost: 10m);
        var customer = await CreateCustomerAsync(client);
        var account = await CreateAccountAsync(client);

        using var postSale = await PostSaleAsync(client, customer, masters, quantity: 3m, unitPrice: 50m);
        postSale.EnsureSuccessStatusCode();
        var sale = await postSale.ReadAsync<MaterialSaleResponse>();

        // An ordinary Finance collection settles part of the remaining credit — a path the sale
        // itself did not create.
        using var createCollection = await client.PostJsonAsync("/api/customer-collections",
            new CustomerCollectionWriteRequest(
                sale.CustomerReceivableId, customer.Id, account.Id, OperationDate,
                "Partial settlement", 50m, Currencies.Try, null));
        createCollection.EnsureSuccessStatusCode();
        var collectionDraft = await createCollection.ReadAsync<CustomerCollectionResponse>();
        using var postCollection = await client.PostEmptyAsync(
            $"/api/customer-collections/{collectionDraft.Id}/post");
        postCollection.EnsureSuccessStatusCode();

        using var reverseSale = await client.PostEmptyAsync($"/api/inventory/material-sales/{sale.Id}/reverse");

        Assert.Equal(HttpStatusCode.Conflict, reverseSale.StatusCode);
        Assert.Equal(InventoryErrorCodes.ActiveCustomerCollection, (await reverseSale.ReadProblemAsync()).Code);
    }

    private static async Task<MaterialSaleResponse> CreateSaleDraftAsync(
        HttpClient client,
        PartyResponse customer,
        Masters masters,
        decimal quantity,
        decimal unitPrice,
        decimal cashAmount = 0m,
        FinancialAccountResponse? account = null)
    {
        using var response = await client.PostJsonAsync(
            "/api/inventory/material-sales",
            new MaterialSaleWriteRequest(
                customer.Id, null, masters.Warehouse.Id, OperationDate, "INV-07 verification",
                "INV-07 note", cashAmount, account?.Id,
                [new MaterialSaleLineWriteRequest(masters.Product.Id, quantity, unitPrice)]));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<MaterialSaleResponse>();
    }

    private static async Task<HttpResponseMessage> PostSaleAsync(
        HttpClient client,
        PartyResponse customer,
        Masters masters,
        decimal quantity,
        decimal unitPrice,
        decimal cashAmount = 0m,
        FinancialAccountResponse? account = null)
    {
        var draft = await CreateSaleDraftAsync(client, customer, masters, quantity, unitPrice, cashAmount, account);
        return await client.PostEmptyAsync($"/api/inventory/material-sales/{draft.Id}/post");
    }

    private static async Task<CustomerReturnResponse> CreateReturnDraftAsync(
        HttpClient client,
        MaterialSaleResponse sale,
        MaterialSaleLineResponse saleLine,
        decimal quantity)
    {
        using var create = await client.PostJsonAsync(
            "/api/inventory/customer-returns",
            new CustomerReturnWriteRequest(
                sale.Id, OperationDate, "INV-07 return verification",
                [new CustomerReturnLineWriteRequest(saleLine.Id, quantity)]));
        create.EnsureSuccessStatusCode();
        return await create.ReadAsync<CustomerReturnResponse>();
    }

    private static async Task<HttpResponseMessage> PostReturnAsync(
        HttpClient client,
        MaterialSaleResponse sale,
        MaterialSaleLineResponse saleLine,
        decimal quantity)
    {
        var draft = await CreateReturnDraftAsync(client, sale, saleLine, quantity);
        return await client.PostEmptyAsync($"/api/inventory/customer-returns/{draft.Id}/post");
    }

    private static async Task<PartyResponse> CreateCustomerAsync(HttpClient client)
    {
        using var response = await client.PostJsonAsync(
            "/api/parties",
            new PartyWriteRequest(
                $"Customer {Guid.NewGuid():N}"[..28], PartyKind.Organization, [PartyRole.Customer]));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<PartyResponse>();
    }

    private static async Task<FinancialAccountResponse> CreateAccountAsync(HttpClient client)
    {
        using var response = await client.PostJsonAsync("/api/financial-accounts",
            new FinancialAccountWriteRequest(
                $"BANK-{Guid.NewGuid():N}"[..12], "Sales bank", FinancialAccountType.Bank));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<FinancialAccountResponse>();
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

    private static async Task PostOpeningStockAsync(HttpClient client, Masters masters, decimal quantity)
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
                        StockMovementDirection.In, 1m),
                ]));
        create.EnsureSuccessStatusCode();
        var draft = await create.ReadAsync<StockDocumentResponse>();
        using var post = await client.PostEmptyAsync(
            $"/api/inventory/opening-stock-documents/{draft.Id}/post");
        post.EnsureSuccessStatusCode();
    }

    private static async Task PostValuationOpeningAsync(HttpClient client, Masters masters, decimal unitCost)
    {
        using var create = await client.PostJsonAsync(
            "/api/inventory/stock-valuation-openings",
            new StockValuationOpeningWriteRequest(
                OperationDate,
                "INV-07 açılış değerlemesi",
                [new StockValuationOpeningLineWriteRequest(masters.Product.Id, masters.Warehouse.Id, unitCost)]));
        create.EnsureSuccessStatusCode();
        var draft = await create.ReadAsync<StockValuationOpeningResponse>();
        using var post = await client.PostEmptyAsync(
            $"/api/inventory/stock-valuation-openings/{draft.Id}/post");
        post.EnsureSuccessStatusCode();
    }

    private static async Task PostGoodsReceiptAsync(
        HttpClient client, Masters masters, decimal quantity, decimal unitPrice)
    {
        var supplier = await CreateSupplierAsync(client);
        using var create = await client.PostJsonAsync(
            "/api/inventory/goods-receipts",
            new GoodsReceiptWriteRequest(
                supplier.Id, masters.Warehouse.Id, OperationDate, Currencies.Try,
                "INV-X", "DSP-X", "PO-X", "Intervening purchase",
                [new GoodsReceiptLineWriteRequest(masters.Product.Id, quantity, unitPrice)]));
        create.EnsureSuccessStatusCode();
        var draft = await create.ReadAsync<GoodsReceiptResponse>();
        using var post = await client.PostEmptyAsync($"/api/inventory/goods-receipts/{draft.Id}/post");
        post.EnsureSuccessStatusCode();
    }

    private static async Task<decimal> OnHandQuantityAsync(ConstructionErpDbContext db, Masters masters) =>
        await db.StockMovements.AsNoTracking()
            .Where(movement => movement.ProductId == masters.Product.Id
                               && movement.WarehouseId == masters.Warehouse.Id)
            .SumAsync(movement => movement.SignedQuantity, TestContext.Current.CancellationToken);

    private static async Task<decimal> OnHandValueAsync(ConstructionErpDbContext db, Masters masters) =>
        await db.StockCostEntries.AsNoTracking()
            .Where(entry => entry.ProductId == masters.Product.Id && entry.WarehouseId == masters.Warehouse.Id)
            .SumAsync(entry => entry.SignedCostValue, TestContext.Current.CancellationToken);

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
