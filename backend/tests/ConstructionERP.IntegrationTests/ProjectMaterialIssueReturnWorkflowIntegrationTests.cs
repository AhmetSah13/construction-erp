using System.Net;
using ConstructionERP.Application.Finance;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Application.Projects;
using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Inventory;
using ConstructionERP.Domain.Projects;
using ConstructionERP.Infrastructure.Persistence;
using ConstructionERP.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ConstructionERP.IntegrationTests;

/// <summary>
/// INV-06B: project material issue and return posting/reversal against real PostgreSQL, and their
/// project-cost Finance effect (ADR-011 INV-06 sections 6-10, ADR-007 INV-06 amendment).
/// </summary>
[Collection(ApiCollectionDefinition.Name)]
public sealed class ProjectMaterialIssueReturnWorkflowIntegrationTests(PostgresDatabaseFixture database)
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
        await PostOpeningStockAsync(client, masters, 10m); // No cost: unvalued.
        var project = await CreateProjectAsync(client);

        var draft = await CreateIssueDraftAsync(client, project, masters, 2m);
        using var post = await client.PostEmptyAsync(
            $"/api/inventory/project-material-issues/{draft.Id}/post");

        Assert.Equal(HttpStatusCode.Conflict, post.StatusCode);
        Assert.Equal(
            InventoryErrorCodes.ValuationNotActivated, (await post.ReadProblemAsync()).Code);

        await using var db = CreateDbContext();
        Assert.Equal(
            ProjectMaterialDocumentStatus.Draft, await IssueStatusAsync(db, draft.Id));
        Assert.Equal(0, await db.StockMovements.CountAsync(
            movement => movement.SourceType == StockMovementSourceType.ProjectIssue,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Post_FreezesLineCostAtTheMovingAverage_AndChargesProjectCostAtomically()
    {
        var masters = await CreateMastersAsync("POST");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        await PostOpeningStockAsync(client, masters, 10m);
        await PostValuationOpeningAsync(client, masters, unitCost: 20m); // Value = 200.
        var project = await CreateProjectAsync(client);

        using var post = await PostIssueAsync(client, project, masters, 3m);
        post.EnsureSuccessStatusCode();
        var issue = await post.ReadAsync<ProjectMaterialIssueResponse>();

        var line = Assert.Single(issue.Lines);
        Assert.Equal(20m, line.UnitCost);
        Assert.Equal(60m, line.LineCost);
        Assert.Equal(60m, issue.TotalCost);
        Assert.Equal(ProjectMaterialDocumentStatus.Posted, issue.Status);

        await using var db = CreateDbContext();
        Assert.Equal(7m, await OnHandQuantityAsync(db, masters));
        Assert.Equal(140m, await OnHandValueAsync(db, masters));

        var costMovement = await db.FinancialMovements.AsNoTracking().SingleAsync(
            movement => movement.ProjectMaterialIssueId == issue.Id,
            TestContext.Current.CancellationToken);
        Assert.Equal(FinancialMovementKind.ProjectMaterialIssueCost, costMovement.Kind);
        Assert.Equal(FinancialPositionType.ProjectCost, costMovement.PositionType);
        Assert.Equal(60m, costMovement.SignedAmount);
        Assert.Null(costMovement.PartyId);
        Assert.Null(costMovement.FinancialAccountId);
        Assert.Null(costMovement.ExpenseId);
        Assert.Equal(project.Id, costMovement.ProjectId);
    }

    [Fact]
    public async Task Post_RollsBackTheWholeDocumentWhenStockIsInsufficient()
    {
        var masters = await CreateMastersAsync("STOCKOUT");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        await PostOpeningStockAsync(client, masters, 5m);
        await PostValuationOpeningAsync(client, masters, unitCost: 10m);
        var project = await CreateProjectAsync(client);

        var draft = await CreateIssueDraftAsync(client, project, masters, 6m);
        using var post = await client.PostEmptyAsync(
            $"/api/inventory/project-material-issues/{draft.Id}/post");

        Assert.Equal(HttpStatusCode.Conflict, post.StatusCode);
        Assert.Equal(InventoryErrorCodes.InsufficientStock, (await post.ReadProblemAsync()).Code);

        await using var db = CreateDbContext();
        Assert.Equal(
            ProjectMaterialDocumentStatus.Draft, await IssueStatusAsync(db, draft.Id));
        Assert.Equal(0, await db.FinancialMovements.CountAsync(
            movement => movement.ProjectMaterialIssueId == draft.Id,
            TestContext.Current.CancellationToken));
        Assert.Equal(5m, await OnHandQuantityAsync(db, masters));
    }

    [Fact]
    public async Task ArchivedProject_CannotReceiveANewPostedIssue()
    {
        var masters = await CreateMastersAsync("ARCHIVED");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        await PostOpeningStockAsync(client, masters, 5m);
        await PostValuationOpeningAsync(client, masters, unitCost: 10m);
        var project = await CreateProjectAsync(client);
        var draft = await CreateIssueDraftAsync(client, project, masters, 1m);

        using var archive = await client.PostEmptyAsync($"/api/projects/{project.Id}/archive");
        archive.EnsureSuccessStatusCode();

        using var post = await client.PostEmptyAsync(
            $"/api/inventory/project-material-issues/{draft.Id}/post");

        Assert.Equal(HttpStatusCode.Conflict, post.StatusCode);
        Assert.Equal(InventoryErrorCodes.ArchivedProject, (await post.ReadProblemAsync()).Code);
    }

    [Fact]
    public async Task Reverse_RestoresStockValueAndCancelsTheProjectCost()
    {
        var masters = await CreateMastersAsync("REVERSE");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        await PostOpeningStockAsync(client, masters, 10m);
        await PostValuationOpeningAsync(client, masters, unitCost: 15m); // Value = 150.
        var project = await CreateProjectAsync(client);

        using var post = await PostIssueAsync(client, project, masters, 4m);
        post.EnsureSuccessStatusCode();
        var issue = await post.ReadAsync<ProjectMaterialIssueResponse>();

        using var reverse = await client.PostEmptyAsync(
            $"/api/inventory/project-material-issues/{issue.Id}/reverse");
        reverse.EnsureSuccessStatusCode();
        var reversed = await reverse.ReadAsync<ProjectMaterialIssueResponse>();

        Assert.Equal(ProjectMaterialDocumentStatus.Reversed, reversed.Status);

        await using var db = CreateDbContext();
        Assert.Equal(10m, await OnHandQuantityAsync(db, masters));
        Assert.Equal(150m, await OnHandValueAsync(db, masters));

        var costMovements = await db.FinancialMovements.AsNoTracking()
            .Where(movement => movement.ProjectMaterialIssueId == issue.Id)
            .ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, costMovements.Count);
        Assert.Equal(0m, costMovements.Sum(movement => movement.SignedAmount));
        Assert.Contains(costMovements, movement =>
            movement.Kind == FinancialMovementKind.ProjectMaterialIssueCostReversal);
    }

    [Fact]
    public async Task FullReturn_RecoversExactlyTheFrozenIssueCost_EvenAfterAnInterveningPurchase()
    {
        var masters = await CreateMastersAsync("FULLRETURN");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        await PostOpeningStockAsync(client, masters, 10m);
        await PostValuationOpeningAsync(client, masters, unitCost: 10m); // Value = 100.
        var project = await CreateProjectAsync(client);

        using var postIssue = await PostIssueAsync(client, project, masters, 5m); // Freezes 50.
        postIssue.EnsureSuccessStatusCode();
        var issue = await postIssue.ReadAsync<ProjectMaterialIssueResponse>();
        var issueLine = Assert.Single(issue.Lines);
        Assert.Equal(50m, issueLine.LineCost);

        // A purchase in between changes the pair's moving average before the return posts. The
        // return must still recover exactly the original 50, never the new blended average.
        await PostGoodsReceiptAsync(client, masters, quantity: 5m, unitPrice: 100m);

        using var postReturn = await PostReturnAsync(client, issue, issueLine, 5m);
        postReturn.EnsureSuccessStatusCode();
        var projectReturn = await postReturn.ReadAsync<ProjectMaterialReturnResponse>();

        Assert.Equal(50m, projectReturn.TotalCost);
        Assert.Equal(50m, Assert.Single(projectReturn.Lines).LineTotal);

        await using var db = CreateDbContext();
        var returnCredit = await db.FinancialMovements.AsNoTracking().SingleAsync(
            movement => movement.ProjectMaterialReturnId == projectReturn.Id,
            TestContext.Current.CancellationToken);
        Assert.Equal(FinancialMovementKind.ProjectMaterialReturnCredit, returnCredit.Kind);
        Assert.Equal(-50m, returnCredit.SignedAmount);
    }

    [Fact]
    public async Task Return_CannotExceedTheIssuedQuantity()
    {
        var masters = await CreateMastersAsync("EXCEED");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        await PostOpeningStockAsync(client, masters, 10m);
        await PostValuationOpeningAsync(client, masters, unitCost: 10m);
        var project = await CreateProjectAsync(client);

        using var postIssue = await PostIssueAsync(client, project, masters, 3m);
        postIssue.EnsureSuccessStatusCode();
        var issue = await postIssue.ReadAsync<ProjectMaterialIssueResponse>();
        var issueLine = Assert.Single(issue.Lines);

        // Both drafts are created before either posts, so the create-time advisory check cannot
        // hide the authoritative one taken under the issue-line lock (mirrors
        // SupplierReturnWorkflowIntegrationTests.CumulativeReturnQuantity_CannotExceedTheReceivedQuantity).
        var first = await CreateReturnDraftAsync(client, issue, issueLine, 2m);
        var second = await CreateReturnDraftAsync(client, issue, issueLine, 2m);

        using var postFirst = await client.PostEmptyAsync(
            $"/api/inventory/project-material-returns/{first.Id}/post");
        postFirst.EnsureSuccessStatusCode();
        using var postSecond = await client.PostEmptyAsync(
            $"/api/inventory/project-material-returns/{second.Id}/post");

        Assert.Equal(HttpStatusCode.Conflict, postSecond.StatusCode);
        Assert.Equal(
            InventoryErrorCodes.ReturnQuantityExceeded, (await postSecond.ReadProblemAsync()).Code);
    }

    [Fact]
    public async Task Issue_CannotBeReversedWhileAnActivePostedReturnReferencesIt()
    {
        var masters = await CreateMastersAsync("ACTIVERETURN");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        await PostOpeningStockAsync(client, masters, 10m);
        await PostValuationOpeningAsync(client, masters, unitCost: 10m);
        var project = await CreateProjectAsync(client);

        using var postIssue = await PostIssueAsync(client, project, masters, 5m);
        postIssue.EnsureSuccessStatusCode();
        var issue = await postIssue.ReadAsync<ProjectMaterialIssueResponse>();
        var issueLine = Assert.Single(issue.Lines);

        using var postReturn = await PostReturnAsync(client, issue, issueLine, 2m);
        postReturn.EnsureSuccessStatusCode();

        using var reverseIssue = await client.PostEmptyAsync(
            $"/api/inventory/project-material-issues/{issue.Id}/reverse");

        Assert.Equal(HttpStatusCode.Conflict, reverseIssue.StatusCode);
        Assert.Equal(
            InventoryErrorCodes.ActiveProjectReturn, (await reverseIssue.ReadProblemAsync()).Code);
    }

    [Fact]
    public async Task ProjectCostSummary_AddsMaterialFiguresWithoutChangingNetProjectCost()
    {
        var masters = await CreateMastersAsync("SUMMARY");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        await PostOpeningStockAsync(client, masters, 10m);
        await PostValuationOpeningAsync(client, masters, unitCost: 10m); // Value = 100.
        var project = await CreateProjectAsync(client);

        using var postIssue = await PostIssueAsync(client, project, masters, 6m); // Freezes 60.
        postIssue.EnsureSuccessStatusCode();
        var issue = await postIssue.ReadAsync<ProjectMaterialIssueResponse>();
        var issueLine = Assert.Single(issue.Lines);

        using var postReturn = await PostReturnAsync(client, issue, issueLine, 2m); // Credits 20.
        postReturn.EnsureSuccessStatusCode();

        using var costResponse = await client.GetAsync(
            $"/api/projects/{project.Id}/cost-summary", TestContext.Current.CancellationToken);
        costResponse.EnsureSuccessStatusCode();
        var cost = await costResponse.ReadAsync<ProjectCostSummaryResponse>();

        Assert.Equal(0m, cost.NetProjectCost);
        Assert.Equal(60m, cost.MaterialIssueCostAmount);
        Assert.Equal(20m, cost.MaterialReturnCreditAmount);
        Assert.Equal(40m, cost.NetMaterialCost);
        Assert.Equal(40m, cost.TotalProjectCost);
    }

    [Fact]
    public async Task ConcurrentIssuePosts_ForTheLastAvailableStock_LetOnlyOneWin()
    {
        var masters = await CreateMastersAsync("RACE");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        await PostOpeningStockAsync(client, masters, 5m);
        await PostValuationOpeningAsync(client, masters, unitCost: 10m);
        var project = await CreateProjectAsync(client);

        var first = await CreateIssueDraftAsync(client, project, masters, 3m);
        var second = await CreateIssueDraftAsync(client, project, masters, 3m);
        using var clientA = await factory.CreateAdministratorClientAsync();
        using var clientB = await factory.CreateAdministratorClientAsync();

        var responses = await RaceAsync(
            () => clientA.PostEmptyAsync($"/api/inventory/project-material-issues/{first.Id}/post"),
            () => clientB.PostEmptyAsync($"/api/inventory/project-material-issues/{second.Id}/post"));
        using var responseA = responses[0];
        using var responseB = responses[1];

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        var loser = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal(
            InventoryErrorCodes.InsufficientStock, (await loser.ReadProblemAsync()).Code);

        await using var db = CreateDbContext();
        Assert.Equal(2m, await OnHandQuantityAsync(db, masters));
    }

    private static async Task<ProjectMaterialIssueResponse> CreateIssueDraftAsync(
        HttpClient client,
        ProjectResponse project,
        Masters masters,
        decimal quantity)
    {
        using var response = await client.PostJsonAsync(
            "/api/inventory/project-material-issues",
            new ProjectMaterialIssueWriteRequest(
                project.Id, masters.Warehouse.Id, OperationDate, "INV-06B verification",
                [new ProjectMaterialIssueLineWriteRequest(masters.Product.Id, quantity)]));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<ProjectMaterialIssueResponse>();
    }

    private static async Task<HttpResponseMessage> PostIssueAsync(
        HttpClient client, ProjectResponse project, Masters masters, decimal quantity)
    {
        var draft = await CreateIssueDraftAsync(client, project, masters, quantity);
        return await client.PostEmptyAsync(
            $"/api/inventory/project-material-issues/{draft.Id}/post");
    }

    private static async Task<ProjectMaterialReturnResponse> CreateReturnDraftAsync(
        HttpClient client,
        ProjectMaterialIssueResponse issue,
        ProjectMaterialIssueLineResponse issueLine,
        decimal quantity)
    {
        using var create = await client.PostJsonAsync(
            "/api/inventory/project-material-returns",
            new ProjectMaterialReturnWriteRequest(
                issue.Id, OperationDate, "INV-06B return verification",
                [new ProjectMaterialReturnLineWriteRequest(issueLine.Id, quantity)]));
        create.EnsureSuccessStatusCode();
        return await create.ReadAsync<ProjectMaterialReturnResponse>();
    }

    private static async Task<HttpResponseMessage> PostReturnAsync(
        HttpClient client,
        ProjectMaterialIssueResponse issue,
        ProjectMaterialIssueLineResponse issueLine,
        decimal quantity)
    {
        var draft = await CreateReturnDraftAsync(client, issue, issueLine, quantity);
        return await client.PostEmptyAsync(
            $"/api/inventory/project-material-returns/{draft.Id}/post");
    }

    private static async Task<ProjectResponse> CreateProjectAsync(HttpClient client)
    {
        using var response = await client.PostJsonAsync(
            "/api/projects",
            new ProjectWriteRequest(
                $"SITE-{Guid.NewGuid():N}"[..12], "INV-06B project", ProjectStatus.Active));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<ProjectResponse>();
    }

    private static async Task PostOpeningStockAsync(
        HttpClient client, Masters masters, decimal quantity)
    {
        // Opening-stock lines always require a unit cost on the request (ADR-011 INV-06 section
        // 4), even before cutover: the value is simply discarded rather than written as a cost
        // entry until an operator activates valuation.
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

    private static async Task PostValuationOpeningAsync(
        HttpClient client, Masters masters, decimal unitCost)
    {
        using var create = await client.PostJsonAsync(
            "/api/inventory/stock-valuation-openings",
            new StockValuationOpeningWriteRequest(
                OperationDate,
                "INV-06B açılış değerlemesi",
                [new StockValuationOpeningLineWriteRequest(
                    masters.Product.Id, masters.Warehouse.Id, unitCost)]));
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
        using var post = await client.PostEmptyAsync(
            $"/api/inventory/goods-receipts/{draft.Id}/post");
        post.EnsureSuccessStatusCode();
    }

    private static async Task<ConstructionERP.Application.Parties.PartyResponse> CreateSupplierAsync(
        HttpClient client)
    {
        using var response = await client.PostJsonAsync(
            "/api/parties",
            new ConstructionERP.Application.Parties.PartyWriteRequest(
                $"Supplier {Guid.NewGuid():N}"[..28],
                ConstructionERP.Domain.Parties.PartyKind.Organization,
                [ConstructionERP.Domain.Parties.PartyRole.Supplier]));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<ConstructionERP.Application.Parties.PartyResponse>();
    }

    private static async Task<decimal> OnHandQuantityAsync(
        ConstructionErpDbContext db, Masters masters) =>
        await db.StockMovements.AsNoTracking()
            .Where(movement => movement.ProductId == masters.Product.Id
                               && movement.WarehouseId == masters.Warehouse.Id)
            .SumAsync(movement => movement.SignedQuantity, TestContext.Current.CancellationToken);

    private static async Task<decimal> OnHandValueAsync(
        ConstructionErpDbContext db, Masters masters) =>
        await db.StockCostEntries.AsNoTracking()
            .Where(entry => entry.ProductId == masters.Product.Id
                            && entry.WarehouseId == masters.Warehouse.Id)
            .SumAsync(entry => entry.SignedCostValue, TestContext.Current.CancellationToken);

    private static async Task<ProjectMaterialDocumentStatus> IssueStatusAsync(
        ConstructionErpDbContext db, Guid issueId) =>
        (await db.ProjectMaterialIssues.AsNoTracking().SingleAsync(
            item => item.Id == issueId, TestContext.Current.CancellationToken)).Status;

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
