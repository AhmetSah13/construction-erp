using System.Net;
using ConstructionERP.Application.Common;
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

[Collection(ApiCollectionDefinition.Name)]
public sealed class GoodsReceiptWorkflowIntegrationTests(PostgresDatabaseFixture database)
    : IAsyncLifetime
{
    private static readonly DateTime UtcNow =
        new(2026, 8, 2, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly OperationDate = new(2026, 8, 1);

    public async ValueTask InitializeAsync() => await database.ResetApplicationDataAsync();
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task DraftReceipt_CreateUpdateListAndDetail_PersistTheDraft()
    {
        var masters = await CreateMastersAsync("DRAFT", quantityScale: 3);
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var supplier = await CreateSupplierAsync(client);

        var created = await CreateReceiptAsync(client, supplier.Id, masters, 2.125m, 40m);

        Assert.Equal(PurchasingDocumentStatus.Draft, created.Status);
        Assert.Equal(85m, created.TotalAmount);
        Assert.Null(created.ExpenseId);
        Assert.Single(created.Lines);

        using var update = await client.PutJsonAsync(
            $"/api/inventory/goods-receipts/{created.Id}",
            ReceiptRequest(supplier.Id, masters, 3.250m, 12.5m) with
            {
                ExternalInvoiceNumber = "INV-UPDATED",
                Note = "Updated draft receipt",
            });
        update.EnsureSuccessStatusCode();
        var updated = await update.ReadAsync<GoodsReceiptResponse>();

        Assert.Equal(40.63m, updated.TotalAmount);
        Assert.Equal("INV-UPDATED", updated.ExternalInvoiceNumber);
        Assert.Equal("Updated draft receipt", updated.Note);

        using var listResponse = await client.GetAsync(
            $"/api/inventory/goods-receipts?status=Draft&supplierPartyId={supplier.Id}",
            TestContext.Current.CancellationToken);
        listResponse.EnsureSuccessStatusCode();
        var list = await listResponse.ReadAsync<PagedResult<GoodsReceiptResponse>>();
        Assert.Equal(created.Id, Assert.Single(list.Items).Id);
        Assert.Equal(1, list.TotalCount);

        using var detailResponse = await client.GetAsync(
            $"/api/inventory/goods-receipts/{created.Id}",
            TestContext.Current.CancellationToken);
        detailResponse.EnsureSuccessStatusCode();
        var detail = await detailResponse.ReadAsync<GoodsReceiptResponse>();
        Assert.Equal(updated.Id, detail.Id);
        Assert.Equal(updated.TotalAmount, detail.TotalAmount);
        Assert.Equal(updated.ExternalInvoiceNumber, detail.ExternalInvoiceNumber);
        Assert.Equal(updated.Note, detail.Note);
        Assert.Equal(Assert.Single(updated.Lines), Assert.Single(detail.Lines));
    }

    [Fact]
    public async Task Post_AtomicallyCreatesInboundStockPostedInventoryExpenseAndSupplierLiability()
    {
        using var context = await CreateReceiptContextAsync("POST", 4m, 125m);

        using var post = await context.Client.PostEmptyAsync(
            $"/api/inventory/goods-receipts/{context.Receipt.Id}/post");
        post.EnsureSuccessStatusCode();
        var posted = await post.ReadAsync<GoodsReceiptResponse>();

        Assert.Equal(PurchasingDocumentStatus.Posted, posted.Status);
        Assert.NotNull(posted.ExpenseId);

        await using var db = CreateDbContext();
        var stock = await db.StockMovements.AsNoTracking().SingleAsync(
            movement => movement.SourceType == StockMovementSourceType.PurchaseReceipt
                && movement.SourceDocumentId == posted.Id,
            TestContext.Current.CancellationToken);
        Assert.Equal(4m, stock.SignedQuantity);
        Assert.Equal(StockMovementKind.Purchase, stock.Kind);

        var expense = await db.Expenses.AsNoTracking().SingleAsync(
            item => item.Id == posted.ExpenseId,
            TestContext.Current.CancellationToken);
        Assert.Equal(ExpenseStatus.Posted, expense.Status);
        Assert.Equal(ExpenseSourceType.PurchaseReceipt, expense.SourceType);
        Assert.Equal(posted.Id, expense.SourceDocumentId);
        Assert.Equal(500m, expense.Amount);

        var liability = await db.FinancialMovements.AsNoTracking().SingleAsync(
            movement => movement.ExpenseId == expense.Id,
            TestContext.Current.CancellationToken);
        Assert.Equal(FinancialMovementKind.SupplierExpenseLiability, liability.Kind);
        Assert.Equal(500m, liability.SignedAmount);
        Assert.Equal(context.Supplier.Id, liability.PartyId);
    }

    [Fact]
    public async Task FailedPost_RollsBackReceiptStockAndFinanceEffects()
    {
        using var context = await CreateReceiptContextAsync("POST-ROLLBACK", 3m, 80m);

        await using (var db = CreateDbContext())
        {
            db.Expenses.Add(Expense.CreatePostedPurchaseReceipt(
                Guid.CreateVersion7(), context.Receipt.Id, context.Supplier.Id,
                OperationDate, 1m, "blocking-source", UtcNow));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        using var post = await context.Client.PostEmptyAsync(
            $"/api/inventory/goods-receipts/{context.Receipt.Id}/post");

        Assert.Equal(HttpStatusCode.Conflict, post.StatusCode);

        await using var verify = CreateDbContext();
        var receipt = await verify.GoodsReceipts.AsNoTracking().SingleAsync(
            item => item.Id == context.Receipt.Id,
            TestContext.Current.CancellationToken);
        Assert.Equal(PurchasingDocumentStatus.Draft, receipt.Status);
        Assert.Null(receipt.ExpenseId);
        Assert.Equal(0, await verify.StockMovements.CountAsync(
            movement => movement.SourceType == StockMovementSourceType.PurchaseReceipt
                && movement.SourceDocumentId == context.Receipt.Id,
            TestContext.Current.CancellationToken));
        Assert.Equal(1, await verify.Expenses.CountAsync(
            expense => expense.SourceDocumentId == context.Receipt.Id,
            TestContext.Current.CancellationToken));
        Assert.Equal(0, await verify.FinancialMovements.CountAsync(
            movement => movement.Description.Contains(context.Receipt.ReceiptNumber),
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ConcurrentAndDuplicatePost_IsRetrySafe()
    {
        using var context = await CreateReceiptContextAsync("POST-RACE", 2m, 70m);
        using var clientA = await context.Factory.CreateAdministratorClientAsync();
        using var clientB = await context.Factory.CreateAdministratorClientAsync();
        var path = $"/api/inventory/goods-receipts/{context.Receipt.Id}/post";

        var responses = await RaceAsync(
            () => clientA.PostEmptyAsync(path),
            () => clientB.PostEmptyAsync(path));
        using var responseA = responses[0];
        using var responseB = responses[1];

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        using var retry = await context.Client.PostEmptyAsync(path);
        Assert.Equal(HttpStatusCode.Conflict, retry.StatusCode);

        await using var db = CreateDbContext();
        Assert.Equal(1, await db.StockMovements.CountAsync(
            movement => movement.SourceType == StockMovementSourceType.PurchaseReceipt
                && movement.SourceDocumentId == context.Receipt.Id,
            TestContext.Current.CancellationToken));
        Assert.Equal(1, await db.Expenses.CountAsync(
            expense => expense.SourceType == ExpenseSourceType.PurchaseReceipt
                && expense.SourceDocumentId == context.Receipt.Id,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Reverse_RestoresStockAndFinanceEffects()
    {
        using var context = await CreatePostedReceiptContextAsync("REVERSE", 5m, 60m);

        using var reverse = await context.Client.PostEmptyAsync(
            $"/api/inventory/goods-receipts/{context.Receipt.Id}/reverse");
        reverse.EnsureSuccessStatusCode();
        var reversed = await reverse.ReadAsync<GoodsReceiptResponse>();

        Assert.Equal(PurchasingDocumentStatus.Reversed, reversed.Status);

        await using var db = CreateDbContext();
        Assert.Equal(0m, await db.StockMovements
            .Where(movement => movement.ProductId == context.Masters.Product.Id
                && movement.WarehouseId == context.Masters.Warehouse.Id)
            .SumAsync(movement => movement.SignedQuantity, TestContext.Current.CancellationToken));

        var original = await db.Expenses.AsNoTracking().SingleAsync(
            expense => expense.Id == context.Receipt.ExpenseId,
            TestContext.Current.CancellationToken);
        Assert.Equal(ExpenseStatus.Reversed, original.Status);
        var counter = await db.Expenses.AsNoTracking().SingleAsync(
            expense => expense.ReversalOfExpenseId == original.Id,
            TestContext.Current.CancellationToken);
        Assert.Equal(ExpenseSourceType.PurchaseReceiptReversal, counter.SourceType);
        Assert.Equal(context.Receipt.Id, counter.SourceDocumentId);
        Assert.Equal(0m, await db.FinancialMovements
            .Where(movement => movement.PartyId == context.Supplier.Id)
            .SumAsync(movement => movement.SignedAmount, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ConcurrentAndDuplicateReverse_IsRetrySafe()
    {
        using var context = await CreatePostedReceiptContextAsync("REVERSE-RACE", 2m, 90m);
        using var clientA = await context.Factory.CreateAdministratorClientAsync();
        using var clientB = await context.Factory.CreateAdministratorClientAsync();
        var path = $"/api/inventory/goods-receipts/{context.Receipt.Id}/reverse";

        var responses = await RaceAsync(
            () => clientA.PostEmptyAsync(path),
            () => clientB.PostEmptyAsync(path));
        using var responseA = responses[0];
        using var responseB = responses[1];

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        using var retry = await context.Client.PostEmptyAsync(path);
        Assert.Equal(HttpStatusCode.Conflict, retry.StatusCode);

        await using var db = CreateDbContext();
        Assert.Equal(1, await db.StockMovements.CountAsync(
            movement => movement.SourceType == StockMovementSourceType.PurchaseReceipt
                && movement.SourceDocumentId == context.Receipt.Id
                && movement.ReversalOfStockMovementId != null,
            TestContext.Current.CancellationToken));
        Assert.Equal(1, await db.Expenses.CountAsync(
            expense => expense.ReversalOfExpenseId == context.Receipt.ExpenseId,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Reverse_IsBlockedByActiveSupplierPayment()
    {
        using var context = await CreatePostedReceiptContextAsync("PAYMENT-BLOCK", 4m, 100m);
        var account = await CreateAccountAsync(context.Client);
        using var createPayment = await context.Client.PostJsonAsync(
            "/api/payments",
            new SupplierPaymentWriteRequest(
                context.Receipt.ExpenseId, context.Supplier.Id, account.Id, OperationDate,
                "Purchase receipt settlement", 100m));
        createPayment.EnsureSuccessStatusCode();
        var payment = await createPayment.ReadAsync<SupplierPaymentResponse>();
        using (var postPayment = await context.Client.PostEmptyAsync($"/api/payments/{payment.Id}/post"))
        {
            postPayment.EnsureSuccessStatusCode();
        }

        using var reverse = await context.Client.PostEmptyAsync(
            $"/api/inventory/goods-receipts/{context.Receipt.Id}/reverse");

        Assert.Equal(HttpStatusCode.Conflict, reverse.StatusCode);
        Assert.Equal(InventoryErrorCodes.ActiveSupplierPayment, (await reverse.ReadProblemAsync()).Code);
        await AssertReceiptRemainsPostedAsync(context);
    }

    [Fact]
    public async Task Reverse_IsBlockedWhenStockCannotBeRemoved()
    {
        using var context = await CreatePostedReceiptContextAsync("STOCK-BLOCK", 5m, 100m);
        var adjustment = new StockDocumentWriteRequest(
            OperationDate,
            StockAdjustmentReasonCode.Loss,
            "Consume receipt stock",
            [new(context.Masters.Product.Id, context.Masters.Warehouse.Id, 5m, StockMovementDirection.Out)]);
        using var create = await context.Client.PostJsonAsync("/api/inventory/adjustments", adjustment);
        create.EnsureSuccessStatusCode();
        var document = await create.ReadAsync<StockDocumentResponse>();
        using (var post = await context.Client.PostEmptyAsync($"/api/inventory/adjustments/{document.Id}/post"))
        {
            post.EnsureSuccessStatusCode();
        }

        using var reverse = await context.Client.PostEmptyAsync(
            $"/api/inventory/goods-receipts/{context.Receipt.Id}/reverse");

        Assert.Equal(HttpStatusCode.Conflict, reverse.StatusCode);
        Assert.Equal(InventoryErrorCodes.InsufficientStock, (await reverse.ReadProblemAsync()).Code);
        await AssertReceiptRemainsPostedAsync(context);
    }

    [Fact]
    public async Task OrdinaryExpenseUpdateAndReverse_RejectPurchaseReceiptOwnedExpense()
    {
        using var context = await CreatePostedReceiptContextAsync("OWNERSHIP", 2m, 100m);
        var expenseId = context.Receipt.ExpenseId!.Value;

        using var update = await context.Client.PutJsonAsync(
            $"/api/expenses/{expenseId}",
            new ExpenseWriteRequest(
                context.Supplier.Id, null, OperationDate, "Attempted edit", 1m));
        using var reverse = await context.Client.PostEmptyAsync($"/api/expenses/{expenseId}/reverse");

        Assert.Equal(HttpStatusCode.Conflict, update.StatusCode);
        Assert.Equal("purchase_receipt_owned_expense", (await update.ReadProblemAsync()).Code);
        Assert.Equal(HttpStatusCode.Conflict, reverse.StatusCode);
        Assert.Equal("purchase_receipt_owned_expense", (await reverse.ReadProblemAsync()).Code);
    }

    [Fact]
    public async Task PurchaseReceiptExpense_IsExcludedFromOperationalExpenseAndProjectCostTotals()
    {
        using var context = await CreatePostedReceiptContextAsync("TOTALS", 2m, 100m);
        var project = await CreateProjectAsync(context.Client);
        var manual = await CreatePostedManualExpenseAsync(
            context.Client, context.Supplier.Id, project.Id, 75m);

        await using (var db = CreateDbContext())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""UPDATE "Expenses" SET "ProjectId" = {project.Id} WHERE "Id" = {context.Receipt.ExpenseId}""",
                TestContext.Current.CancellationToken);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""UPDATE "FinancialMovements" SET "ProjectId" = {project.Id} WHERE "ExpenseId" = {context.Receipt.ExpenseId}""",
                TestContext.Current.CancellationToken);
        }

        using var expensesResponse = await context.Client.GetAsync(
            $"/api/expenses?supplierPartyId={context.Supplier.Id}&status=Posted",
            TestContext.Current.CancellationToken);
        expensesResponse.EnsureSuccessStatusCode();
        var expenses = await expensesResponse.ReadAsync<PagedResult<ExpenseResponse>>();
        Assert.Equal(1, expenses.TotalCount);
        Assert.Equal(manual.Id, Assert.Single(expenses.Items).Id);

        using var costResponse = await context.Client.GetAsync(
            $"/api/projects/{project.Id}/cost-summary",
            TestContext.Current.CancellationToken);
        costResponse.EnsureSuccessStatusCode();
        var cost = await costResponse.ReadAsync<ProjectCostSummaryResponse>();
        Assert.Equal(75m, cost.PostedExpenseAmount);
        Assert.Equal(75m, cost.NetProjectCost);
        Assert.Equal(1, cost.PostedExpenseCount);
    }

    [Fact]
    public async Task ProjectCostSummary_ExcludesPurchaseReceiptLiabilityAndItsPayment()
    {
        using var context = await CreatePostedReceiptContextAsync("PAYMENT-TOTALS", 2m, 100m);
        var project = await CreateProjectAsync(context.Client);
        var manual = await CreatePostedManualExpenseAsync(
            context.Client, context.Supplier.Id, project.Id, 75m);

        // The receipt expense carries no project of its own, so it is attached to the same
        // project here; its payment then inherits that project from the expense on posting.
        await using (var db = CreateDbContext())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""UPDATE "Expenses" SET "ProjectId" = {project.Id} WHERE "Id" = {context.Receipt.ExpenseId}""",
                TestContext.Current.CancellationToken);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""UPDATE "FinancialMovements" SET "ProjectId" = {project.Id} WHERE "ExpenseId" = {context.Receipt.ExpenseId}""",
                TestContext.Current.CancellationToken);
        }

        var account = await CreateAccountAsync(context.Client);
        await CreatePostedPaymentAsync(
            context.Client, context.Receipt.ExpenseId!.Value, context.Supplier.Id, account.Id, 120m);
        await CreatePostedPaymentAsync(
            context.Client, manual.Id, context.Supplier.Id, account.Id, 25m);

        using var costResponse = await context.Client.GetAsync(
            $"/api/projects/{project.Id}/cost-summary?includeMonthlyBreakdown=true",
            TestContext.Current.CancellationToken);
        costResponse.EnsureSuccessStatusCode();
        var cost = await costResponse.ReadAsync<ProjectCostSummaryResponse>();

        // 1. The 200 purchase-receipt liability is not project cost.
        Assert.Equal(75m, cost.PostedExpenseAmount);
        Assert.Equal(75m, cost.NetProjectCost);
        Assert.Equal(1, cost.PostedExpenseCount);

        // 2. The 120 paid against it does not reduce the project's outstanding payable, which
        //    would otherwise read 75 − 145 = −70.
        Assert.Equal(25m, cost.SupplierPaymentAmount);
        Assert.Equal(50m, cost.OutstandingSupplierPosition);
        Assert.Equal(0m, cost.OpeningSupplierPayableAmount);
        Assert.Equal(0m, cost.OpeningSupplierPayableSettledAmount);

        // 3. The manual expense and its payment still drive the summary, in the totals and in
        //    the monthly breakdown alike.
        var month = Assert.Single(cost.MonthlyBreakdown);
        Assert.Equal((OperationDate.Year, OperationDate.Month), (month.Year, month.Month));
        Assert.Equal(75m, month.PostedExpenseAmount);
        Assert.Equal(0m, month.ReversedExpenseAmount);
        Assert.Equal(75m, month.NetProjectCost);
        Assert.Equal(25m, month.SupplierPaymentAmount);
    }

    private static async Task<SupplierPaymentResponse> CreatePostedPaymentAsync(
        HttpClient client,
        Guid expenseId,
        Guid supplierId,
        Guid accountId,
        decimal amount)
    {
        using var create = await client.PostJsonAsync(
            "/api/payments",
            new SupplierPaymentWriteRequest(
                expenseId, supplierId, accountId, OperationDate, "Settlement", amount));
        create.EnsureSuccessStatusCode();
        var draft = await create.ReadAsync<SupplierPaymentResponse>();
        using var post = await client.PostEmptyAsync($"/api/payments/{draft.Id}/post");
        post.EnsureSuccessStatusCode();
        return await post.ReadAsync<SupplierPaymentResponse>();
    }

    private async Task AssertReceiptRemainsPostedAsync(ReceiptContext context)
    {
        await using var db = CreateDbContext();
        Assert.Equal(PurchasingDocumentStatus.Posted,
            (await db.GoodsReceipts.AsNoTracking().SingleAsync(
                item => item.Id == context.Receipt.Id,
                TestContext.Current.CancellationToken)).Status);
        Assert.Equal(ExpenseStatus.Posted,
            (await db.Expenses.AsNoTracking().SingleAsync(
                item => item.Id == context.Receipt.ExpenseId,
                TestContext.Current.CancellationToken)).Status);
        Assert.Equal(0, await db.Expenses.CountAsync(
            item => item.ReversalOfExpenseId == context.Receipt.ExpenseId,
            TestContext.Current.CancellationToken));
    }

    private async Task<ReceiptContext> CreateReceiptContextAsync(
        string suffix,
        decimal quantity,
        decimal unitPrice)
    {
        var masters = await CreateMastersAsync(suffix, quantityScale: 3);
        var factory = new ApiFactory(database.ConnectionString);
        var client = await factory.CreateAdministratorClientAsync();
        var supplier = await CreateSupplierAsync(client);
        var receipt = await CreateReceiptAsync(client, supplier.Id, masters, quantity, unitPrice);
        return new(factory, client, supplier, masters, receipt);
    }

    private async Task<ReceiptContext> CreatePostedReceiptContextAsync(
        string suffix,
        decimal quantity,
        decimal unitPrice)
    {
        var context = await CreateReceiptContextAsync(suffix, quantity, unitPrice);
        using var post = await context.Client.PostEmptyAsync(
            $"/api/inventory/goods-receipts/{context.Receipt.Id}/post");
        post.EnsureSuccessStatusCode();
        return context with { Receipt = await post.ReadAsync<GoodsReceiptResponse>() };
    }

    private static async Task<GoodsReceiptResponse> CreateReceiptAsync(
        HttpClient client,
        Guid supplierId,
        Masters masters,
        decimal quantity,
        decimal unitPrice)
    {
        using var response = await client.PostJsonAsync(
            "/api/inventory/goods-receipts",
            ReceiptRequest(supplierId, masters, quantity, unitPrice));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<GoodsReceiptResponse>();
    }

    private static GoodsReceiptWriteRequest ReceiptRequest(
        Guid supplierId,
        Masters masters,
        decimal quantity,
        decimal unitPrice) =>
        new(
            supplierId,
            masters.Warehouse.Id,
            OperationDate,
            Currencies.Try,
            "INV-001",
            "DSP-001",
            "PO-001",
            "Focused INV-05B verification",
            [new(masters.Product.Id, quantity, unitPrice)]);

    private async Task<Masters> CreateMastersAsync(string suffix, int quantityScale)
    {
        await using var db = CreateDbContext();
        var unit = UnitOfMeasure.Create(
            new UnitOfMeasureDetails($"U-{suffix}", $"Unit {suffix}", quantityScale), UtcNow);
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
                $"Supplier {Guid.NewGuid():N}"[..28],
                PartyKind.Organization,
                [PartyRole.Supplier]));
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

    private static async Task<ProjectResponse> CreateProjectAsync(HttpClient client)
    {
        using var response = await client.PostJsonAsync(
            "/api/projects",
            new ProjectWriteRequest(
                $"SITE-{Guid.NewGuid():N}"[..12], "INV-05B project", ProjectStatus.Active));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<ProjectResponse>();
    }

    private static async Task<ExpenseResponse> CreatePostedManualExpenseAsync(
        HttpClient client,
        Guid supplierId,
        Guid projectId,
        decimal amount)
    {
        using var create = await client.PostJsonAsync(
            "/api/expenses",
            new ExpenseWriteRequest(
                supplierId, projectId, OperationDate, "Ordinary operating expense", amount));
        create.EnsureSuccessStatusCode();
        var draft = await create.ReadAsync<ExpenseResponse>();
        using var post = await client.PostEmptyAsync($"/api/expenses/{draft.Id}/post");
        post.EnsureSuccessStatusCode();
        return await post.ReadAsync<ExpenseResponse>();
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
