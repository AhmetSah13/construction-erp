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

/// <summary>
/// INV-05C: supplier-return posting and reversal against real PostgreSQL.
/// </summary>
[Collection(ApiCollectionDefinition.Name)]
public sealed class SupplierReturnWorkflowIntegrationTests(PostgresDatabaseFixture database)
    : IAsyncLifetime
{
    private static readonly DateTime UtcNow = new(2026, 8, 2, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly OperationDate = new(2026, 8, 1);

    public async ValueTask InitializeAsync() => await database.ResetApplicationDataAsync();
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task PartialReturns_ReduceStockAndTheReceiptPayableTwice()
    {
        using var context = await CreatePostedReceiptContextAsync("PARTIAL", 10m, 50m);

        var first = await PostReturnAsync(context, 3m);
        var second = await PostReturnAsync(context, 2m);

        Assert.Equal(PurchasingDocumentStatus.Posted, first.Status);
        Assert.Equal(150m, first.TotalAmount);
        Assert.Equal(100m, second.TotalAmount);
        Assert.Equal(50m, Assert.Single(second.Lines).UnitPrice);
        Assert.Equal(10m, Assert.Single(second.Lines).ReceivedQuantity);

        await using var db = CreateDbContext();
        Assert.Equal(5m, await OnHandAsync(db, context));
        Assert.Equal(250m, await OutstandingAsync(db, context));
        Assert.Equal(2, await db.FinancialMovements.CountAsync(
            movement => movement.Kind == FinancialMovementKind.SupplierReturnCredit,
            TestContext.Current.CancellationToken));

        using var list = await context.Client.GetAsync(
            $"/api/inventory/supplier-returns?goodsReceiptId={context.Receipt.Id}&status=Posted",
            TestContext.Current.CancellationToken);
        list.EnsureSuccessStatusCode();
        Assert.Equal(2, (await list.ReadAsync<PagedResult<SupplierReturnResponse>>()).TotalCount);

        using var detail = await context.Client.GetAsync(
            $"/api/inventory/supplier-returns/{first.Id}", TestContext.Current.CancellationToken);
        detail.EnsureSuccessStatusCode();
        Assert.Equal(first.TotalAmount, (await detail.ReadAsync<SupplierReturnResponse>()).TotalAmount);
    }

    [Fact]
    public async Task CumulativeReturnQuantity_CannotExceedTheReceivedQuantity()
    {
        using var context = await CreatePostedReceiptContextAsync("CUMULATIVE", 4m, 100m);

        // Both drafts are created before either posts, so the create-time advisory check cannot
        // hide the authoritative one taken under the receipt-line lock.
        var first = await CreateReturnAsync(context, 3m);
        var second = await CreateReturnAsync(context, 2m);

        using var postFirst = await PostAsync(context, first.Id);
        postFirst.EnsureSuccessStatusCode();
        using var postSecond = await PostAsync(context, second.Id);

        Assert.Equal(HttpStatusCode.Conflict, postSecond.StatusCode);
        Assert.Equal(
            InventoryErrorCodes.ReturnQuantityExceeded,
            (await postSecond.ReadProblemAsync()).Code);

        await using var db = CreateDbContext();
        Assert.Equal(PurchasingDocumentStatus.Draft, await StatusAsync(db, second.Id));
        Assert.Equal(1m, await OnHandAsync(db, context));
        Assert.Equal(100m, await OutstandingAsync(db, context));
    }

    [Fact]
    public async Task ConcurrentPartialReturns_LetOnlyOneWinAndReportAStableConflict()
    {
        using var context = await CreatePostedReceiptContextAsync("RACE", 4m, 100m);
        var first = await CreateReturnAsync(context, 3m);
        var second = await CreateReturnAsync(context, 3m);
        using var clientA = await context.Factory.CreateAdministratorClientAsync();
        using var clientB = await context.Factory.CreateAdministratorClientAsync();

        var responses = await RaceAsync(
            () => clientA.PostEmptyAsync($"/api/inventory/supplier-returns/{first.Id}/post"),
            () => clientB.PostEmptyAsync($"/api/inventory/supplier-returns/{second.Id}/post"));
        using var responseA = responses[0];
        using var responseB = responses[1];

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        var loser = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal(
            InventoryErrorCodes.ReturnQuantityExceeded, (await loser.ReadProblemAsync()).Code);

        await using var db = CreateDbContext();
        Assert.Equal(1m, await OnHandAsync(db, context));
        Assert.Equal(1, await db.FinancialMovements.CountAsync(
            movement => movement.Kind == FinancialMovementKind.SupplierReturnCredit,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Post_IsRejectedWhenSupplierPaymentsConsumedTheReceiptLiability()
    {
        using var context = await CreatePostedReceiptContextAsync("PAYABLE", 4m, 100m);
        var account = await CreateAccountAsync(context.Client);
        await CreatePostedPaymentAsync(context, account.Id, 350m);
        var supplierReturn = await CreateReturnAsync(context, 1m);

        using var post = await PostAsync(context, supplierReturn.Id);

        Assert.Equal(HttpStatusCode.Conflict, post.StatusCode);
        Assert.Equal(InventoryErrorCodes.InsufficientPayable, (await post.ReadProblemAsync()).Code);

        await using var db = CreateDbContext();
        Assert.Equal(PurchasingDocumentStatus.Draft, await StatusAsync(db, supplierReturn.Id));
        Assert.Equal(4m, await OnHandAsync(db, context));
        Assert.Equal(0, await db.FinancialMovements.CountAsync(
            movement => movement.SupplierReturnId != null,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Post_RollsBackTheWholeDocumentWhenStockCannotLeaveTheWarehouse()
    {
        using var context = await CreatePostedReceiptContextAsync("STOCK-BLOCK", 5m, 100m);
        var supplierReturn = await CreateReturnAsync(context, 2m);
        await ConsumeStockAsync(context, 5m);

        using var post = await PostAsync(context, supplierReturn.Id);

        Assert.Equal(HttpStatusCode.Conflict, post.StatusCode);
        Assert.Equal(InventoryErrorCodes.InsufficientStock, (await post.ReadProblemAsync()).Code);

        await using var db = CreateDbContext();
        Assert.Equal(PurchasingDocumentStatus.Draft, await StatusAsync(db, supplierReturn.Id));
        Assert.Equal(0, await db.StockMovements.CountAsync(
            movement => movement.SourceDocumentId == supplierReturn.Id,
            TestContext.Current.CancellationToken));
        Assert.Equal(0, await db.FinancialMovements.CountAsync(
            movement => movement.SupplierReturnId == supplierReturn.Id,
            TestContext.Current.CancellationToken));
        Assert.Equal(500m, await OutstandingAsync(db, context));
    }

    [Fact]
    public async Task DuplicateAndConcurrentPostAndReversal_AreRetrySafe()
    {
        using var context = await CreatePostedReceiptContextAsync("RETRY", 6m, 25m);
        var supplierReturn = await CreateReturnAsync(context, 2m);
        using var clientA = await context.Factory.CreateAdministratorClientAsync();
        using var clientB = await context.Factory.CreateAdministratorClientAsync();
        var postPath = $"/api/inventory/supplier-returns/{supplierReturn.Id}/post";
        var reversePath = $"/api/inventory/supplier-returns/{supplierReturn.Id}/reverse";

        var posts = await RaceAsync(
            () => clientA.PostEmptyAsync(postPath), () => clientB.PostEmptyAsync(postPath));
        using var postA = posts[0];
        using var postB = posts[1];
        Assert.Single(posts, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(posts, response => response.StatusCode == HttpStatusCode.Conflict);
        using (var retryPost = await context.Client.PostEmptyAsync(postPath))
        {
            Assert.Equal(HttpStatusCode.Conflict, retryPost.StatusCode);
        }

        var reversals = await RaceAsync(
            () => clientA.PostEmptyAsync(reversePath), () => clientB.PostEmptyAsync(reversePath));
        using var reverseA = reversals[0];
        using var reverseB = reversals[1];
        Assert.Single(reversals, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(reversals, response => response.StatusCode == HttpStatusCode.Conflict);
        using (var retryReverse = await context.Client.PostEmptyAsync(reversePath))
        {
            Assert.Equal(HttpStatusCode.Conflict, retryReverse.StatusCode);
        }

        await using var db = CreateDbContext();
        Assert.Equal(1, await db.StockMovements.CountAsync(
            movement => movement.SourceDocumentId == supplierReturn.Id
                        && movement.ReversalOfStockMovementId == null,
            TestContext.Current.CancellationToken));
        Assert.Equal(1, await db.StockMovements.CountAsync(
            movement => movement.SourceDocumentId == supplierReturn.Id
                        && movement.ReversalOfStockMovementId != null,
            TestContext.Current.CancellationToken));
        Assert.Equal(2, await db.FinancialMovements.CountAsync(
            movement => movement.SupplierReturnId == supplierReturn.Id,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Reverse_RestoresBothTheStockAndTheReceiptLiability()
    {
        using var context = await CreatePostedReceiptContextAsync("REVERSE", 5m, 60m);
        var posted = await PostReturnAsync(context, 2m);

        using var reverse = await context.Client.PostEmptyAsync(
            $"/api/inventory/supplier-returns/{posted.Id}/reverse");
        reverse.EnsureSuccessStatusCode();
        var reversed = await reverse.ReadAsync<SupplierReturnResponse>();

        Assert.Equal(PurchasingDocumentStatus.Reversed, reversed.Status);
        Assert.NotNull(reversed.ReversedAtUtc);

        await using var db = CreateDbContext();
        Assert.Equal(5m, await OnHandAsync(db, context));
        Assert.Equal(300m, await OutstandingAsync(db, context));
        var credits = await db.FinancialMovements.AsNoTracking()
            .Where(movement => movement.SupplierReturnId == posted.Id)
            .ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, credits.Count);
        Assert.Equal(0m, credits.Sum(movement => movement.SignedAmount));
        Assert.Contains(credits, movement =>
            movement.Kind == FinancialMovementKind.SupplierReturnCreditReversal);
    }

    [Fact]
    public async Task GoodsReceiptReversal_IsBlockedWhileAPostedReturnIsActive()
    {
        using var context = await CreatePostedReceiptContextAsync("RECEIPT-BLOCK", 4m, 75m);
        var posted = await PostReturnAsync(context, 1m);

        using var blocked = await context.Client.PostEmptyAsync(
            $"/api/inventory/goods-receipts/{context.Receipt.Id}/reverse");

        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal(
            InventoryErrorCodes.ActiveSupplierReturn, (await blocked.ReadProblemAsync()).Code);

        await using var db = CreateDbContext();
        Assert.Equal(PurchasingDocumentStatus.Posted, (await db.GoodsReceipts.AsNoTracking()
            .SingleAsync(item => item.Id == context.Receipt.Id,
                TestContext.Current.CancellationToken)).Status);
        Assert.Equal(PurchasingDocumentStatus.Posted, await StatusAsync(db, posted.Id));
    }

    [Fact]
    public async Task SupplierPayment_AboveReducedLiability_IsRejectedAfterAReturn()
    {
        using var context = await CreatePostedReceiptContextAsync("PAY-REJECT", 4m, 100m);
        await PostReturnAsync(context, 1m); // Credits 100; outstanding liability becomes 300.
        var account = await CreateAccountAsync(context.Client);

        using var create = await context.Client.PostJsonAsync(
            "/api/payments",
            new SupplierPaymentWriteRequest(
                context.Receipt.ExpenseId, context.Supplier.Id, account.Id, OperationDate,
                "Overpay attempt", 350m));
        create.EnsureSuccessStatusCode();
        var draft = await create.ReadAsync<SupplierPaymentResponse>();

        using var post = await context.Client.PostEmptyAsync($"/api/payments/{draft.Id}/post");

        Assert.Equal(HttpStatusCode.Conflict, post.StatusCode);

        await using var db = CreateDbContext();
        Assert.Equal(0, await db.FinancialMovements.CountAsync(
            movement => movement.Kind == FinancialMovementKind.SupplierPaymentSettlement,
            TestContext.Current.CancellationToken));
        Assert.Equal(300m, await OutstandingAsync(db, context));
    }

    [Fact]
    public async Task SupplierPayment_UpToReducedLiability_Succeeds()
    {
        using var context = await CreatePostedReceiptContextAsync("PAY-SUCCEED", 4m, 100m);
        await PostReturnAsync(context, 1m); // Credits 100; outstanding liability becomes 300.
        var account = await CreateAccountAsync(context.Client);

        using var create = await context.Client.PostJsonAsync(
            "/api/payments",
            new SupplierPaymentWriteRequest(
                context.Receipt.ExpenseId, context.Supplier.Id, account.Id, OperationDate,
                "Settlement of reduced liability", 300m));
        create.EnsureSuccessStatusCode();
        var draft = await create.ReadAsync<SupplierPaymentResponse>();

        using var post = await context.Client.PostEmptyAsync($"/api/payments/{draft.Id}/post");
        post.EnsureSuccessStatusCode();

        await using var db = CreateDbContext();
        Assert.Equal(0m, await OutstandingAsync(db, context));
    }

    [Fact]
    public async Task SupplierPayment_AfterReturnReversal_CanUseTheOriginalPayableAgain()
    {
        using var context = await CreatePostedReceiptContextAsync("PAY-RESTORE", 4m, 100m);
        var posted = await PostReturnAsync(context, 1m); // Credits 100; outstanding becomes 300.

        using var reverse = await context.Client.PostEmptyAsync(
            $"/api/inventory/supplier-returns/{posted.Id}/reverse");
        reverse.EnsureSuccessStatusCode();

        var account = await CreateAccountAsync(context.Client);
        using var create = await context.Client.PostJsonAsync(
            "/api/payments",
            new SupplierPaymentWriteRequest(
                context.Receipt.ExpenseId, context.Supplier.Id, account.Id, OperationDate,
                "Full settlement after reversal", 400m));
        create.EnsureSuccessStatusCode();
        var draft = await create.ReadAsync<SupplierPaymentResponse>();

        using var post = await context.Client.PostEmptyAsync($"/api/payments/{draft.Id}/post");
        post.EnsureSuccessStatusCode();

        await using var db = CreateDbContext();
        Assert.Equal(0m, await OutstandingAsync(db, context));
    }

    [Fact]
    public async Task SettlementSummary_ReconcilesIncludingSupplierReturnCreditAmount()
    {
        using var context = await CreatePostedReceiptContextAsync("SETTLEMENT", 4m, 100m);
        await PostReturnAsync(context, 1m); // Credits 100.
        var account = await CreateAccountAsync(context.Client);
        using var create = await context.Client.PostJsonAsync(
            "/api/payments",
            new SupplierPaymentWriteRequest(
                context.Receipt.ExpenseId, context.Supplier.Id, account.Id, OperationDate,
                "Partial settlement", 150m));
        create.EnsureSuccessStatusCode();
        var draft = await create.ReadAsync<SupplierPaymentResponse>();
        using (var post = await context.Client.PostEmptyAsync($"/api/payments/{draft.Id}/post"))
        {
            post.EnsureSuccessStatusCode();
        }

        using var summaryResponse = await context.Client.GetAsync(
            $"/api/expenses/{context.Receipt.ExpenseId}/settlement-summary",
            TestContext.Current.CancellationToken);
        summaryResponse.EnsureSuccessStatusCode();
        var summary = await summaryResponse.ReadAsync<ExpenseSettlementSummary>();

        Assert.Equal(400m, summary.ExpenseAmount);
        Assert.Equal(150m, summary.PostedPaymentAmount);
        Assert.Equal(100m, summary.SupplierReturnCreditAmount);
        Assert.Equal(150m, summary.RemainingAmount);
        Assert.False(summary.IsFullySettled);
        Assert.Equal(
            summary.ExpenseAmount - summary.PostedPaymentAmount - summary.SupplierReturnCreditAmount,
            summary.RemainingAmount);
    }

    [Fact]
    public async Task SupplierStatement_ShowsReturnCreditAndReversalRows()
    {
        using var context = await CreatePostedReceiptContextAsync("STATEMENT", 4m, 100m);
        var posted = await PostReturnAsync(context, 1m);

        using var reverse = await context.Client.PostEmptyAsync(
            $"/api/inventory/supplier-returns/{posted.Id}/reverse");
        reverse.EnsureSuccessStatusCode();

        using var statementResponse = await context.Client.GetAsync(
            $"/api/parties/{context.Supplier.Id}/statement",
            TestContext.Current.CancellationToken);
        statementResponse.EnsureSuccessStatusCode();
        var statement = await statementResponse.ReadAsync<PartyStatementResponse>();

        Assert.Contains(statement.Rows.Items, row =>
            row.MovementType == FinancialMovementKind.SupplierReturnCredit
            && row.MovementLabel == "Supplier return");
        Assert.Contains(statement.Rows.Items, row =>
            row.MovementType == FinancialMovementKind.SupplierReturnCreditReversal
            && row.MovementLabel == "Supplier return reversal");

        // The credit and its reversal net to zero, so the original receipt liability closes the
        // statement exactly as it would have with no return at all.
        Assert.Equal(400m, statement.ClosingBalance);
    }

    [Fact]
    public async Task ProjectCostSummary_ExcludesReceiptAndReturnEffects()
    {
        using var context = await CreatePostedReceiptContextAsync("COST", 4m, 100m);
        await PostReturnAsync(context, 1m); // Credits 100 against the receipt-owned expense.
        var project = await CreateProjectAsync(context.Client);
        var manual = await CreatePostedManualExpenseAsync(
            context.Client, context.Supplier.Id, project.Id, 75m);

        // Attach the receipt-owned expense (and its movements, including the return credit) to
        // the project, mirroring how INV-05B proves the same exclusion for receipts alone.
        await using (var db = CreateDbContext())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""UPDATE "Expenses" SET "ProjectId" = {project.Id} WHERE "Id" = {context.Receipt.ExpenseId}""",
                TestContext.Current.CancellationToken);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""UPDATE "FinancialMovements" SET "ProjectId" = {project.Id} WHERE "ExpenseId" = {context.Receipt.ExpenseId}""",
                TestContext.Current.CancellationToken);
        }

        using var costResponse = await context.Client.GetAsync(
            $"/api/projects/{project.Id}/cost-summary?includeMonthlyBreakdown=true",
            TestContext.Current.CancellationToken);
        costResponse.EnsureSuccessStatusCode();
        var cost = await costResponse.ReadAsync<ProjectCostSummaryResponse>();

        Assert.Equal(75m, cost.PostedExpenseAmount);
        Assert.Equal(75m, cost.NetProjectCost);
        Assert.Equal(1, cost.PostedExpenseCount);
        var month = Assert.Single(cost.MonthlyBreakdown);
        Assert.Equal(75m, month.PostedExpenseAmount);
        Assert.Equal(75m, month.NetProjectCost);
    }

    [Fact]
    public async Task ReceiptAndReturnDetail_ExposeRemainingReturnableQuantities()
    {
        using var context = await CreatePostedReceiptContextAsync("REMAINING", 10m, 40m);
        var posted = await PostReturnAsync(context, 3m);

        using var receiptDetail = await context.Client.GetAsync(
            $"/api/inventory/goods-receipts/{context.Receipt.Id}",
            TestContext.Current.CancellationToken);
        receiptDetail.EnsureSuccessStatusCode();
        var receiptLine = Assert.Single((await receiptDetail.ReadAsync<GoodsReceiptResponse>()).Lines);
        Assert.Equal(3m, receiptLine.AlreadyReturnedQuantity);
        Assert.Equal(7m, receiptLine.RemainingReturnableQuantity);

        using var returnDetail = await context.Client.GetAsync(
            $"/api/inventory/supplier-returns/{posted.Id}", TestContext.Current.CancellationToken);
        returnDetail.EnsureSuccessStatusCode();
        var returnLine = Assert.Single((await returnDetail.ReadAsync<SupplierReturnResponse>()).Lines);
        Assert.Equal(10m, returnLine.ReceivedQuantity);
        // A posted return's own quantity is part of the authoritative posted total, so it counts
        // toward its own already-returned figure exactly like any other posted return would.
        Assert.Equal(3m, returnLine.AlreadyReturnedQuantity);
        Assert.Equal(7m, returnLine.RemainingReturnableQuantity);

        var secondDraft = await CreateReturnAsync(context, 2m);
        var secondLine = Assert.Single(secondDraft.Lines);
        Assert.Equal(3m, secondLine.AlreadyReturnedQuantity);
        Assert.Equal(7m, secondLine.RemainingReturnableQuantity);
    }

    [Fact]
    public async Task MultiLineReturn_CalculatesEachLineIndependently()
    {
        await using var seedDb = CreateDbContext();
        var unit = UnitOfMeasure.Create(new UnitOfMeasureDetails("U-MULTI", "Unit Multi", 3), UtcNow);
        var warehouse = Warehouse.Create(new WarehouseDetails("W-MULTI", "Warehouse Multi"), UtcNow);
        var productA = Product.Create(new ProductDetails("P-MULTI-A", "Product Multi A", unit.Id), UtcNow);
        var productB = Product.Create(new ProductDetails("P-MULTI-B", "Product Multi B", unit.Id), UtcNow);
        seedDb.AddRange(unit, warehouse, productA, productB);
        await seedDb.SaveChangesAsync(TestContext.Current.CancellationToken);

        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var supplier = await CreateSupplierAsync(client);

        using var create = await client.PostJsonAsync(
            "/api/inventory/goods-receipts",
            new GoodsReceiptWriteRequest(
                supplier.Id, warehouse.Id, OperationDate, Currencies.Try,
                "INV-MULTI", "DSP-MULTI", "PO-MULTI", "Multi-line receipt",
                [new(productA.Id, 10m, 20m), new(productB.Id, 6m, 15m)]));
        create.EnsureSuccessStatusCode();
        var draft = await create.ReadAsync<GoodsReceiptResponse>();
        using var post = await client.PostEmptyAsync($"/api/inventory/goods-receipts/{draft.Id}/post");
        post.EnsureSuccessStatusCode();
        var receipt = await post.ReadAsync<GoodsReceiptResponse>();
        var lineA = receipt.Lines.Single(line => line.ProductId == productA.Id);
        var lineB = receipt.Lines.Single(line => line.ProductId == productB.Id);

        using var createReturn = await client.PostJsonAsync(
            "/api/inventory/supplier-returns",
            new SupplierReturnWriteRequest(
                receipt.Id, OperationDate, "RET-MULTI", "Multi-line return",
                [new(lineA.Id, 4m), new(lineB.Id, 2m)]));
        createReturn.EnsureSuccessStatusCode();
        var draftReturn = await createReturn.ReadAsync<SupplierReturnResponse>();
        using var postReturn = await client.PostEmptyAsync(
            $"/api/inventory/supplier-returns/{draftReturn.Id}/post");
        postReturn.EnsureSuccessStatusCode();
        var posted = await postReturn.ReadAsync<SupplierReturnResponse>();

        var returnLineA = posted.Lines.Single(line => line.GoodsReceiptLineId == lineA.Id);
        var returnLineB = posted.Lines.Single(line => line.GoodsReceiptLineId == lineB.Id);
        Assert.Equal(4m, returnLineA.Quantity);
        Assert.Equal(2m, returnLineB.Quantity);
        Assert.Equal(80m, returnLineA.LineTotal);
        Assert.Equal(30m, returnLineB.LineTotal);

        using var receiptDetail = await client.GetAsync(
            $"/api/inventory/goods-receipts/{receipt.Id}", TestContext.Current.CancellationToken);
        receiptDetail.EnsureSuccessStatusCode();
        var receiptAfter = await receiptDetail.ReadAsync<GoodsReceiptResponse>();
        var receiptLineA = receiptAfter.Lines.Single(line => line.ProductId == productA.Id);
        var receiptLineB = receiptAfter.Lines.Single(line => line.ProductId == productB.Id);
        Assert.Equal(4m, receiptLineA.AlreadyReturnedQuantity);
        Assert.Equal(6m, receiptLineA.RemainingReturnableQuantity);
        Assert.Equal(2m, receiptLineB.AlreadyReturnedQuantity);
        Assert.Equal(4m, receiptLineB.RemainingReturnableQuantity);
    }

    [Fact]
    public async Task Post_FailsAfterTheSourceReceiptIsReversed()
    {
        using var context = await CreatePostedReceiptContextAsync("RECEIPT-REVERSED", 5m, 40m);
        var draftReturn = await CreateReturnAsync(context, 2m);

        using var reverseReceipt = await context.Client.PostEmptyAsync(
            $"/api/inventory/goods-receipts/{context.Receipt.Id}/reverse");
        reverseReceipt.EnsureSuccessStatusCode();

        using var post = await PostAsync(context, draftReturn.Id);

        Assert.Equal(HttpStatusCode.Conflict, post.StatusCode);
        Assert.Equal(
            InventoryErrorCodes.SourceReceiptNotPosted, (await post.ReadProblemAsync()).Code);

        await using var db = CreateDbContext();
        Assert.Equal(PurchasingDocumentStatus.Draft, await StatusAsync(db, draftReturn.Id));
    }

    private static async Task<ProjectResponse> CreateProjectAsync(HttpClient client)
    {
        using var response = await client.PostJsonAsync(
            "/api/projects",
            new ProjectWriteRequest(
                $"SITE-{Guid.NewGuid():N}"[..12], "INV-05C project", ProjectStatus.Active));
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

    private static async Task<decimal> OnHandAsync(
        ConstructionErpDbContext db,
        ReceiptContext context) =>
        await db.StockMovements.AsNoTracking()
            .Where(movement => movement.ProductId == context.Masters.Product.Id
                               && movement.WarehouseId == context.Masters.Warehouse.Id)
            .SumAsync(movement => movement.SignedQuantity, TestContext.Current.CancellationToken);

    private static async Task<decimal> OutstandingAsync(
        ConstructionErpDbContext db,
        ReceiptContext context) =>
        await db.FinancialMovements.AsNoTracking()
            .Where(movement => movement.ExpenseId == context.Receipt.ExpenseId)
            .SumAsync(movement => movement.SignedAmount, TestContext.Current.CancellationToken);

    private static async Task<PurchasingDocumentStatus> StatusAsync(
        ConstructionErpDbContext db,
        Guid supplierReturnId) =>
        (await db.SupplierReturns.AsNoTracking().SingleAsync(
            item => item.Id == supplierReturnId, TestContext.Current.CancellationToken)).Status;

    private static Task<HttpResponseMessage> PostAsync(ReceiptContext context, Guid id) =>
        context.Client.PostEmptyAsync($"/api/inventory/supplier-returns/{id}/post");

    private static async Task<SupplierReturnResponse> CreateReturnAsync(
        ReceiptContext context,
        decimal quantity)
    {
        using var response = await context.Client.PostJsonAsync(
            "/api/inventory/supplier-returns",
            new SupplierReturnWriteRequest(
                context.Receipt.Id,
                OperationDate,
                "RET-001",
                "Focused INV-05C verification",
                [new(context.Receipt.Lines[0].Id, quantity)]));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<SupplierReturnResponse>();
    }

    private static async Task<SupplierReturnResponse> PostReturnAsync(
        ReceiptContext context,
        decimal quantity)
    {
        var draft = await CreateReturnAsync(context, quantity);
        using var post = await PostAsync(context, draft.Id);
        post.EnsureSuccessStatusCode();
        return await post.ReadAsync<SupplierReturnResponse>();
    }

    private static async Task ConsumeStockAsync(ReceiptContext context, decimal quantity)
    {
        using var create = await context.Client.PostJsonAsync(
            "/api/inventory/adjustments",
            new StockDocumentWriteRequest(
                OperationDate,
                StockAdjustmentReasonCode.Loss,
                "Consume received stock",
                [new(context.Masters.Product.Id, context.Masters.Warehouse.Id, quantity,
                    StockMovementDirection.Out)]));
        create.EnsureSuccessStatusCode();
        var document = await create.ReadAsync<StockDocumentResponse>();
        using var post = await context.Client.PostEmptyAsync(
            $"/api/inventory/adjustments/{document.Id}/post");
        post.EnsureSuccessStatusCode();
    }

    private static async Task CreatePostedPaymentAsync(
        ReceiptContext context,
        Guid accountId,
        decimal amount)
    {
        using var create = await context.Client.PostJsonAsync(
            "/api/payments",
            new SupplierPaymentWriteRequest(
                context.Receipt.ExpenseId, context.Supplier.Id, accountId, OperationDate,
                "Receipt settlement", amount));
        create.EnsureSuccessStatusCode();
        var draft = await create.ReadAsync<SupplierPaymentResponse>();
        using var post = await context.Client.PostEmptyAsync($"/api/payments/{draft.Id}/post");
        post.EnsureSuccessStatusCode();
    }

    private async Task<ReceiptContext> CreatePostedReceiptContextAsync(
        string suffix,
        decimal quantity,
        decimal unitPrice)
    {
        var masters = await CreateMastersAsync(suffix);
        var logCapture = new TestLogCapture();
        var factory = new ApiFactory(database.ConnectionString, logCapture);
        var client = await factory.CreateAdministratorClientAsync();
        var supplier = await CreateSupplierAsync(client);

        using var create = await client.PostJsonAsync(
            "/api/inventory/goods-receipts",
            new GoodsReceiptWriteRequest(
                supplier.Id, masters.Warehouse.Id, OperationDate, Currencies.Try,
                "INV-001", "DSP-001", "PO-001", "INV-05C source receipt",
                [new(masters.Product.Id, quantity, unitPrice)]));
        if (!create.IsSuccessStatusCode)
        {
            var body = await create.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            var logs = string.Join(Environment.NewLine, logCapture.Snapshot());
            Assert.Fail(
                $"POST /api/inventory/goods-receipts failed with {(int)create.StatusCode} "
                + $"{create.StatusCode}. Body: {body}{Environment.NewLine}"
                + $"--- captured server logs ---{Environment.NewLine}{logs}");
        }

        var draft = await create.ReadAsync<GoodsReceiptResponse>();

        using var post = await client.PostEmptyAsync(
            $"/api/inventory/goods-receipts/{draft.Id}/post");
        post.EnsureSuccessStatusCode();
        return new(factory, client, supplier, masters, await post.ReadAsync<GoodsReceiptResponse>());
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
