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
/// INV-05C residual allocation: partial returns must settle each source receipt line to exactly
/// the liability that line raised, never a cent more or less.
/// </summary>
[Collection(ApiCollectionDefinition.Name)]
public sealed class SupplierReturnCreditAllocationTests(PostgresDatabaseFixture database)
    : IAsyncLifetime
{
    private static readonly DateTime UtcNow = new(2026, 8, 2, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly OperationDate = new(2026, 8, 1);

    public async ValueTask InitializeAsync() => await database.ResetApplicationDataAsync();
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task PartialReturns_OfAnOverRoundedLine_CreditExactlyTheReceiptLiability()
    {
        // 3 x 0.105 rounds once to 0.32. Rounding each unit on its own would credit 0.33.
        using var context = await CreatePostedReceiptContextAsync("ROUND-UP", 3m, 0.105m);
        Assert.Equal(0.32m, context.Receipt.TotalAmount);

        var first = await PostReturnAsync(context, 1m);
        var second = await PostReturnAsync(context, 1m);
        var third = await PostReturnAsync(context, 1m);

        Assert.Equal(0.11m, first.TotalAmount);
        Assert.Equal(0.11m, second.TotalAmount);

        // The completing return takes the residual, a cent under its own rounding, instead of
        // being rejected for exceeding what is left of the liability.
        Assert.Equal(0.10m, third.TotalAmount);

        await using var db = CreateDbContext();
        Assert.Equal(0.32m, await CreditedTotalAsync(db, context));
        Assert.Equal(0m, await OutstandingAsync(db, context));
    }

    [Fact]
    public async Task FinalReturn_ReceivesTheMissingCent_WhenPartialRoundingUnderShoots()
    {
        // 3 x 0.104 rounds once to 0.31. Rounding each unit on its own would credit only 0.30.
        using var context = await CreatePostedReceiptContextAsync("ROUND-DOWN", 3m, 0.104m);
        Assert.Equal(0.31m, context.Receipt.TotalAmount);

        var first = await PostReturnAsync(context, 1m);
        var second = await PostReturnAsync(context, 1m);
        var third = await PostReturnAsync(context, 1m);

        Assert.Equal(0.10m, first.TotalAmount);
        Assert.Equal(0.10m, second.TotalAmount);
        Assert.Equal(0.11m, third.TotalAmount);

        await using var db = CreateDbContext();
        Assert.Equal(0.31m, await CreditedTotalAsync(db, context));
        Assert.Equal(0m, await OutstandingAsync(db, context));
    }

    [Fact]
    public async Task FullPhysicalReturn_LeavesZeroReceiptLiability()
    {
        using var context = await CreatePostedReceiptContextAsync("FULL", 3m, 0.105m);

        var posted = await PostReturnAsync(context, 3m);

        Assert.Equal(0.32m, posted.TotalAmount);

        await using var db = CreateDbContext();
        Assert.Equal(0.32m, await CreditedTotalAsync(db, context));
        Assert.Equal(0m, await OutstandingAsync(db, context));
        Assert.Equal(0m, await db.StockMovements.AsNoTracking()
            .Where(movement => movement.ProductId == context.Masters.Product.Id
                               && movement.WarehouseId == context.Masters.Warehouse.Id)
            .SumAsync(movement => movement.SignedQuantity, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MultiLineReturns_AllocateResidualsPerSourceLineIndependently()
    {
        // One line rounds up (0.315 -> 0.32), the other rounds down (0.312 -> 0.31).
        using var context = await CreateMultiLineReceiptContextAsync("MULTI", 0.105m, 0.104m);
        var lineA = context.Receipt.Lines.Single(line => line.ProductId == context.Masters.Product.Id);
        var lineB = context.Receipt.Lines.Single(line => line.ProductId == context.SecondProduct.Id);
        Assert.Equal(0.63m, context.Receipt.TotalAmount);

        await PostMultiLineReturnAsync(context, 1m, 1m);
        await PostMultiLineReturnAsync(context, 1m, 1m);
        var third = await PostMultiLineReturnAsync(context, 1m, 1m);

        // Each source line settles on its own residual: A gives back a cent, B takes one.
        Assert.Equal(0.10m, third.Lines.Single(line => line.GoodsReceiptLineId == lineA.Id).LineTotal);
        Assert.Equal(0.11m, third.Lines.Single(line => line.GoodsReceiptLineId == lineB.Id).LineTotal);

        await using var db = CreateDbContext();
        Assert.Equal(0.32m, await CreditedForReceiptLineAsync(db, lineA.Id));
        Assert.Equal(0.31m, await CreditedForReceiptLineAsync(db, lineB.Id));
        Assert.Equal(0m, await OutstandingAsync(db, context));
    }

    [Fact]
    public async Task Reversal_RestoresTheExactOriginallyCreditedAmount()
    {
        using var context = await CreatePostedReceiptContextAsync("REVERSE", 3m, 0.105m);
        await PostReturnAsync(context, 1m);
        await PostReturnAsync(context, 1m);

        // Credited 0.10 by residual allocation, not the 0.11 its own rounding would give.
        var completing = await PostReturnAsync(context, 1m);
        Assert.Equal(0.10m, completing.TotalAmount);

        using var reverse = await context.Client.PostEmptyAsync(
            $"/api/inventory/supplier-returns/{completing.Id}/reverse");
        reverse.EnsureSuccessStatusCode();

        await using var db = CreateDbContext();
        var movements = await db.FinancialMovements.AsNoTracking()
            .Where(movement => movement.SupplierReturnId == completing.Id)
            .OrderBy(movement => movement.Kind)
            .ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, movements.Count);
        Assert.Equal(-0.10m, movements.Single(movement =>
            movement.Kind == FinancialMovementKind.SupplierReturnCredit).SignedAmount);
        Assert.Equal(0.10m, movements.Single(movement =>
            movement.Kind == FinancialMovementKind.SupplierReturnCreditReversal).SignedAmount);
        Assert.Equal(0m, movements.Sum(movement => movement.SignedAmount));

        // The reversal frees both the quantity and its exact credit, so the line can be
        // returned again and still settle at the original liability.
        Assert.Equal(0.10m, await OutstandingAsync(db, context));
        var reposted = await PostReturnAsync(context, 1m);
        Assert.Equal(0.10m, reposted.TotalAmount);
    }

    [Fact]
    public async Task SettlementSummary_AndPayments_ReconcileAfterResidualAllocation()
    {
        using var context = await CreatePostedReceiptContextAsync("SETTLE", 3m, 0.105m);
        await PostReturnAsync(context, 1m);
        await PostReturnAsync(context, 1m);

        using var summaryResponse = await context.Client.GetAsync(
            $"/api/expenses/{context.Receipt.ExpenseId}/settlement-summary",
            TestContext.Current.CancellationToken);
        summaryResponse.EnsureSuccessStatusCode();
        var summary = await summaryResponse.ReadAsync<ExpenseSettlementSummary>();

        Assert.Equal(0.32m, summary.ExpenseAmount);
        Assert.Equal(0m, summary.PostedPaymentAmount);
        Assert.Equal(0.22m, summary.SupplierReturnCreditAmount);
        Assert.Equal(0.10m, summary.RemainingAmount);
        Assert.Equal(
            summary.ExpenseAmount - summary.PostedPaymentAmount - summary.SupplierReturnCreditAmount,
            summary.RemainingAmount);

        // Paying exactly the reduced remainder settles the receipt to zero.
        var account = await CreateAccountAsync(context.Client);
        using var create = await context.Client.PostJsonAsync(
            "/api/payments",
            new SupplierPaymentWriteRequest(
                context.Receipt.ExpenseId, context.Supplier.Id, account.Id, OperationDate,
                "Settlement of reduced liability", 0.10m));
        create.EnsureSuccessStatusCode();
        var draft = await create.ReadAsync<SupplierPaymentResponse>();
        using var post = await context.Client.PostEmptyAsync($"/api/payments/{draft.Id}/post");
        post.EnsureSuccessStatusCode();

        await using var db = CreateDbContext();
        Assert.Equal(0m, await OutstandingAsync(db, context));
    }

    private static async Task<decimal> CreditedTotalAsync(
        ConstructionErpDbContext db,
        ReceiptContext context) =>
        await db.SupplierReturns.AsNoTracking()
            .Where(item => item.GoodsReceiptId == context.Receipt.Id
                           && item.Status == PurchasingDocumentStatus.Posted)
            .SelectMany(item => item.Lines)
            .SumAsync(line => (decimal?)line.CreditedAmount, TestContext.Current.CancellationToken)
        ?? 0m;

    private static async Task<decimal> CreditedForReceiptLineAsync(
        ConstructionErpDbContext db,
        Guid goodsReceiptLineId) =>
        await db.SupplierReturns.AsNoTracking()
            .Where(item => item.Status == PurchasingDocumentStatus.Posted)
            .SelectMany(item => item.Lines)
            .Where(line => line.GoodsReceiptLineId == goodsReceiptLineId)
            .SumAsync(line => (decimal?)line.CreditedAmount, TestContext.Current.CancellationToken)
        ?? 0m;

    private static async Task<decimal> OutstandingAsync(
        ConstructionErpDbContext db,
        ReceiptContext context) =>
        await db.FinancialMovements.AsNoTracking()
            .Where(movement => movement.ExpenseId == context.Receipt.ExpenseId)
            .SumAsync(movement => movement.SignedAmount, TestContext.Current.CancellationToken);

    private static async Task<SupplierReturnResponse> PostReturnAsync(
        ReceiptContext context,
        decimal quantity)
    {
        using var create = await context.Client.PostJsonAsync(
            "/api/inventory/supplier-returns",
            new SupplierReturnWriteRequest(
                context.Receipt.Id, OperationDate, "RET-001", "Residual allocation",
                [new(context.Receipt.Lines[0].Id, quantity)]));
        create.EnsureSuccessStatusCode();
        var draft = await create.ReadAsync<SupplierReturnResponse>();

        using var post = await context.Client.PostEmptyAsync(
            $"/api/inventory/supplier-returns/{draft.Id}/post");
        post.EnsureSuccessStatusCode();
        return await post.ReadAsync<SupplierReturnResponse>();
    }

    private static async Task<SupplierReturnResponse> PostMultiLineReturnAsync(
        ReceiptContext context,
        decimal firstQuantity,
        decimal secondQuantity)
    {
        var lineA = context.Receipt.Lines.Single(line => line.ProductId == context.Masters.Product.Id);
        var lineB = context.Receipt.Lines.Single(line => line.ProductId == context.SecondProduct.Id);

        using var create = await context.Client.PostJsonAsync(
            "/api/inventory/supplier-returns",
            new SupplierReturnWriteRequest(
                context.Receipt.Id, OperationDate, "RET-MULTI", "Residual allocation",
                [new(lineA.Id, firstQuantity), new(lineB.Id, secondQuantity)]));
        create.EnsureSuccessStatusCode();
        var draft = await create.ReadAsync<SupplierReturnResponse>();

        using var post = await context.Client.PostEmptyAsync(
            $"/api/inventory/supplier-returns/{draft.Id}/post");
        post.EnsureSuccessStatusCode();
        return await post.ReadAsync<SupplierReturnResponse>();
    }

    private async Task<ReceiptContext> CreatePostedReceiptContextAsync(
        string suffix,
        decimal quantity,
        decimal unitPrice)
    {
        var masters = await CreateMastersAsync(suffix);
        var factory = new ApiFactory(database.ConnectionString);
        var client = await factory.CreateAdministratorClientAsync();
        var supplier = await CreateSupplierAsync(client);

        return new(
            factory, client, supplier, masters, masters.Product,
            await PostReceiptAsync(
                client, supplier.Id, masters.Warehouse.Id,
                [new(masters.Product.Id, quantity, unitPrice)]));
    }

    private async Task<ReceiptContext> CreateMultiLineReceiptContextAsync(
        string suffix,
        decimal firstUnitPrice,
        decimal secondUnitPrice)
    {
        var masters = await CreateMastersAsync(suffix);
        Product secondProduct;

        await using (var db = CreateDbContext())
        {
            secondProduct = Product.Create(
                new ProductDetails($"P2-{suffix}", $"Second product {suffix}", masters.Unit.Id),
                UtcNow);
            db.Add(secondProduct);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var factory = new ApiFactory(database.ConnectionString);
        var client = await factory.CreateAdministratorClientAsync();
        var supplier = await CreateSupplierAsync(client);

        return new(
            factory, client, supplier, masters, secondProduct,
            await PostReceiptAsync(
                client, supplier.Id, masters.Warehouse.Id,
                [
                    new(masters.Product.Id, 3m, firstUnitPrice),
                    new(secondProduct.Id, 3m, secondUnitPrice),
                ]));
    }

    private static async Task<GoodsReceiptResponse> PostReceiptAsync(
        HttpClient client,
        Guid supplierId,
        Guid warehouseId,
        IReadOnlyList<GoodsReceiptLineWriteRequest> lines)
    {
        using var create = await client.PostJsonAsync(
            "/api/inventory/goods-receipts",
            new GoodsReceiptWriteRequest(
                supplierId, warehouseId, OperationDate, Currencies.Try,
                "INV-001", "DSP-001", "PO-001", "Residual allocation source", lines));
        create.EnsureSuccessStatusCode();
        var draft = await create.ReadAsync<GoodsReceiptResponse>();

        using var post = await client.PostEmptyAsync(
            $"/api/inventory/goods-receipts/{draft.Id}/post");
        post.EnsureSuccessStatusCode();
        return await post.ReadAsync<GoodsReceiptResponse>();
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

    private static async Task<FinancialAccountResponse> CreateAccountAsync(HttpClient client)
    {
        using var response = await client.PostJsonAsync(
            "/api/financial-accounts",
            new FinancialAccountWriteRequest(
                $"CASH-{Guid.NewGuid():N}"[..12], "Petty cash", FinancialAccountType.Cash));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<FinancialAccountResponse>();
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
        Product SecondProduct,
        GoodsReceiptResponse Receipt) : IDisposable
    {
        public void Dispose()
        {
            Client.Dispose();
            Factory.Dispose();
        }
    }
}
