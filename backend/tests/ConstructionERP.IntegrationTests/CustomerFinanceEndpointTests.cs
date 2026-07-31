using System.Net;
using ConstructionERP.Application.Finance;
using ConstructionERP.Application.Parties;
using ConstructionERP.Application.Projects;
using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Parties;
using ConstructionERP.Domain.Projects;
using ConstructionERP.Infrastructure.Persistence;
using ConstructionERP.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConstructionERP.IntegrationTests;

[Collection(ApiCollectionDefinition.Name)]
public sealed class CustomerFinanceEndpointTests(PostgresDatabaseFixture database) : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await database.ResetApplicationDataAsync();
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData("/api/customer-receivables")]
    [InlineData("/api/customer-collections")]
    [InlineData("/api/parties/0198f2d0-0000-7000-8000-000000000000/receivable-statement")]
    [InlineData("/api/projects/0198f2d0-0000-7000-8000-000000000000/revenue-summary")]
    public async Task CustomerFinanceReads_RejectUnauthenticatedRequests(string path)
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ReceivableCollectionAndReversals_AreReflectedInAllReadModels()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var customer = await CreateCustomerAsync(client);
        var project = await CreateProjectAsync(client, customer.Id);
        var account = await CreateAccountAsync(client);
        var receivable = await CreateAndPostReceivableAsync(client, customer.Id, project.Id, 1_000m);

        using var postReceivableTwice = await client.PostEmptyAsync(
            $"/api/customer-receivables/{receivable.Id}/post");
        Assert.Equal(HttpStatusCode.Conflict, postReceivableTwice.StatusCode);
        using var updatePostedReceivable = await client.PutJsonAsync(
            $"/api/customer-receivables/{receivable.Id}",
            new CustomerReceivableWriteRequest(customer.Id, project.Id, new DateOnly(2026, 7, 30),
                new DateOnly(2026, 8, 30), "Cannot edit", 1_000m));
        Assert.Equal(HttpStatusCode.Conflict, updatePostedReceivable.StatusCode);

        var collection = await CreateCollectionAsync(client, receivable.Id, customer.Id, account.Id, 400m);
        using var postCollection = await client.PostEmptyAsync($"/api/customer-collections/{collection.Id}/post");
        postCollection.EnsureSuccessStatusCode();
        using var postCollectionTwice = await client.PostEmptyAsync(
            $"/api/customer-collections/{collection.Id}/post");
        Assert.Equal(HttpStatusCode.Conflict, postCollectionTwice.StatusCode);
        using var updatePostedCollection = await client.PutJsonAsync(
            $"/api/customer-collections/{collection.Id}",
            new CustomerCollectionWriteRequest(receivable.Id, customer.Id, account.Id,
                new DateOnly(2026, 7, 30), "Cannot edit", 400m));
        Assert.Equal(HttpStatusCode.Conflict, updatePostedCollection.StatusCode);

        using var settlementResponse = await client.GetAsync(
            $"/api/customer-receivables/{receivable.Id}/settlement-summary",
            TestContext.Current.CancellationToken);
        settlementResponse.EnsureSuccessStatusCode();
        var settlement = await settlementResponse.ReadAsync<ReceivableSettlementSummary>();
        Assert.Equal(400m, settlement.PostedCollectionAmount);
        Assert.Equal(600m, settlement.RemainingAmount);

        var statement = await GetAsync<ReceivableStatementResponse>(client,
            $"/api/parties/{customer.Id}/receivable-statement");
        Assert.Equal(1_000m, statement.TotalReceivableIncrease);
        Assert.Equal(400m, statement.TotalCollections);
        Assert.Equal(600m, statement.ClosingBalance);
        Assert.Equal(2, statement.Rows.TotalCount);

        var revenue = await GetAsync<ProjectRevenueSummaryResponse>(client,
            $"/api/projects/{project.Id}/revenue-summary");
        Assert.Equal(1_000m, revenue.NetReceivableAmount);
        Assert.Equal(400m, revenue.CollectedAmount);
        Assert.Equal(600m, revenue.OutstandingAmount);

        var accountSummary = await GetAsync<FinancialAccountSummaryResponse>(client,
            $"/api/financial-accounts/{account.Id}/summary");
        Assert.Equal(400m, accountSummary.TotalInflow);
        Assert.Equal(400m, accountSummary.NetMovementAmount);

        using var blockedReverse = await client.PostEmptyAsync(
            $"/api/customer-receivables/{receivable.Id}/reverse");
        Assert.Equal(HttpStatusCode.Conflict, blockedReverse.StatusCode);

        await using (var blockedScope = factory.Services.CreateAsyncScope())
        {
            var db = blockedScope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();
            Assert.Equal(ReceivableStatus.Posted, (await db.CustomerReceivables.AsNoTracking()
                .SingleAsync(x => x.Id == receivable.Id, TestContext.Current.CancellationToken)).Status);
            Assert.False(await db.CustomerReceivables.AsNoTracking().AnyAsync(
                x => x.ReversalOfReceivableId == receivable.Id,
                TestContext.Current.CancellationToken));
            Assert.False(await db.FinancialMovements.AsNoTracking().AnyAsync(
                x => x.PartyId == customer.Id
                    && x.Kind == FinancialMovementKind.CustomerReceivableReversal,
                TestContext.Current.CancellationToken));
        }

        using var reverseCollection = await client.PostEmptyAsync(
            $"/api/customer-collections/{collection.Id}/reverse");
        reverseCollection.EnsureSuccessStatusCode();
        using var reverseCollectionTwice = await client.PostEmptyAsync(
            $"/api/customer-collections/{collection.Id}/reverse");
        Assert.Equal(HttpStatusCode.Conflict, reverseCollectionTwice.StatusCode);

        settlement = await GetAsync<ReceivableSettlementSummary>(client,
            $"/api/customer-receivables/{receivable.Id}/settlement-summary");
        Assert.Equal(0m, settlement.PostedCollectionAmount);
        Assert.Equal(1_000m, settlement.RemainingAmount);
        statement = await GetAsync<ReceivableStatementResponse>(client,
            $"/api/parties/{customer.Id}/receivable-statement");
        Assert.Equal(1_000m, statement.ClosingBalance);
        accountSummary = await GetAsync<FinancialAccountSummaryResponse>(client,
            $"/api/financial-accounts/{account.Id}/summary");
        Assert.Equal(400m, accountSummary.TotalInflow);
        Assert.Equal(400m, accountSummary.TotalReversedInflow);
        Assert.Equal(0m, accountSummary.NetMovementAmount);

        using var reverseReceivable = await client.PostEmptyAsync(
            $"/api/customer-receivables/{receivable.Id}/reverse");
        reverseReceivable.EnsureSuccessStatusCode();

        statement = await GetAsync<ReceivableStatementResponse>(client,
            $"/api/parties/{customer.Id}/receivable-statement");
        Assert.Equal(0m, statement.ClosingBalance);
        accountSummary = await GetAsync<FinancialAccountSummaryResponse>(client,
            $"/api/financial-accounts/{account.Id}/summary");
        Assert.Equal(400m, accountSummary.TotalInflow);
        Assert.Equal(400m, accountSummary.TotalReversedInflow);
        Assert.Equal(0m, accountSummary.NetMovementAmount);
    }

    [Fact]
    public async Task CollectionPosting_PreventsOverCollection()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var customer = await CreateCustomerAsync(client);
        var account = await CreateAccountAsync(client);
        var receivable = await CreateAndPostReceivableAsync(client, customer.Id, null, 100m);
        var first = await CreateCollectionAsync(client, receivable.Id, customer.Id, account.Id, 60m);
        var second = await CreateCollectionAsync(client, receivable.Id, customer.Id, account.Id, 60m);

        using var postFirst = await client.PostEmptyAsync($"/api/customer-collections/{first.Id}/post");
        postFirst.EnsureSuccessStatusCode();
        using var postSecond = await client.PostEmptyAsync($"/api/customer-collections/{second.Id}/post");

        Assert.Equal(HttpStatusCode.Conflict, postSecond.StatusCode);
        var settlement = await GetAsync<ReceivableSettlementSummary>(client,
            $"/api/customer-receivables/{receivable.Id}/settlement-summary");
        Assert.Equal(60m, settlement.PostedCollectionAmount);
    }

    [Fact]
    public async Task DraftCollection_DoesNotBlockReceivableReversal()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var customer = await CreateCustomerAsync(client);
        var account = await CreateAccountAsync(client);
        var receivable = await CreateAndPostReceivableAsync(client, customer.Id, null, 100m);
        var draft = await CreateCollectionAsync(client, receivable.Id, customer.Id, account.Id, 40m);

        using var reverse = await client.PostEmptyAsync(
            $"/api/customer-receivables/{receivable.Id}/reverse");

        reverse.EnsureSuccessStatusCode();
        var storedDraft = await GetAsync<CustomerCollectionResponse>(client,
            $"/api/customer-collections/{draft.Id}");
        Assert.Equal(CollectionStatus.Draft, storedDraft.Status);
    }

    [Fact]
    public async Task ConcurrentCollectionPosts_CannotOvercollect()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var setup = await factory.CreateAdministratorClientAsync();
        var customer = await CreateCustomerAsync(setup);
        var account = await CreateAccountAsync(setup);
        var receivable = await CreateAndPostReceivableAsync(setup, customer.Id, null, 100m);
        var first = await CreateCollectionAsync(setup, receivable.Id, customer.Id, account.Id, 60m);
        var second = await CreateCollectionAsync(setup, receivable.Id, customer.Id, account.Id, 60m);
        using var clientA = await factory.CreateAdministratorClientAsync();
        using var clientB = await factory.CreateAdministratorClientAsync();

        var responses = await Task.WhenAll(
            clientA.PostEmptyAsync($"/api/customer-collections/{first.Id}/post"),
            clientB.PostEmptyAsync($"/api/customer-collections/{second.Id}/post"));
        using var responseA = responses[0];
        using var responseB = responses[1];

        Assert.Single(responses, response => response.IsSuccessStatusCode);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        var settlement = await GetAsync<ReceivableSettlementSummary>(setup,
            $"/api/customer-receivables/{receivable.Id}/settlement-summary");
        Assert.Equal(60m, settlement.PostedCollectionAmount);
        Assert.Equal(40m, settlement.RemainingAmount);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();
        var stored = await db.CustomerCollections.AsNoTracking()
            .Where(x => x.Id == first.Id || x.Id == second.Id)
            .ToListAsync(TestContext.Current.CancellationToken);
        Assert.Single(stored, x => x.Status == CollectionStatus.Posted);
        Assert.Single(stored, x => x.Status == CollectionStatus.Draft);
        Assert.Single(await db.FinancialMovements.AsNoTracking()
            .Where(x => x.CustomerCollectionId == first.Id || x.CustomerCollectionId == second.Id)
            .ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ConcurrentCollectionPostAndReceivableReversal_RemainAtomicAndConsistent()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var setup = await factory.CreateAdministratorClientAsync();
        var customer = await CreateCustomerAsync(setup);
        var account = await CreateAccountAsync(setup);
        var receivable = await CreateAndPostReceivableAsync(setup, customer.Id, null, 100m);
        var collection = await CreateCollectionAsync(setup, receivable.Id, customer.Id, account.Id, 40m);
        using var clientA = await factory.CreateAdministratorClientAsync();
        using var clientB = await factory.CreateAdministratorClientAsync();

        var responses = await Task.WhenAll(
            clientA.PostEmptyAsync($"/api/customer-collections/{collection.Id}/post"),
            clientB.PostEmptyAsync($"/api/customer-receivables/{receivable.Id}/reverse"));
        using var postResponse = responses[0];
        using var reverseResponse = responses[1];

        Assert.Single(responses, response => response.IsSuccessStatusCode);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();
        var storedReceivable = await db.CustomerReceivables.AsNoTracking()
            .SingleAsync(x => x.Id == receivable.Id, TestContext.Current.CancellationToken);
        var storedCollection = await db.CustomerCollections.AsNoTracking()
            .SingleAsync(x => x.Id == collection.Id, TestContext.Current.CancellationToken);
        var collectionMovements = await db.FinancialMovements.AsNoTracking().CountAsync(
            x => x.CustomerCollectionId == collection.Id,
            TestContext.Current.CancellationToken);
        var reversalRecords = await db.CustomerReceivables.AsNoTracking().CountAsync(
            x => x.ReversalOfReceivableId == receivable.Id,
            TestContext.Current.CancellationToken);
        var reversalMovements = await db.FinancialMovements.AsNoTracking().CountAsync(
            x => x.PartyId == customer.Id
                && x.Kind == FinancialMovementKind.CustomerReceivableReversal,
            TestContext.Current.CancellationToken);

        if (storedReceivable.Status == ReceivableStatus.Reversed)
        {
            Assert.Equal(CollectionStatus.Draft, storedCollection.Status);
            Assert.Equal(0, collectionMovements);
            Assert.Equal(1, reversalRecords);
            Assert.Equal(1, reversalMovements);
        }
        else
        {
            Assert.Equal(ReceivableStatus.Posted, storedReceivable.Status);
            Assert.Equal(CollectionStatus.Posted, storedCollection.Status);
            Assert.Equal(1, collectionMovements);
            Assert.Equal(0, reversalRecords);
            Assert.Equal(0, reversalMovements);
        }
    }

    [Fact]
    public async Task PayableAndReceivableReportsAndAccountTotals_RemainSeparated()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var party = await CreatePartyAsync(client, [PartyRole.Customer, PartyRole.Supplier]);
        var project = await CreateProjectAsync(client, party.Id);
        var account = await CreateAccountAsync(client);
        var receivable = await CreateAndPostReceivableAsync(client, party.Id, project.Id, 1_000m);
        var collection = await CreateCollectionAsync(client, receivable.Id, party.Id, account.Id, 400m);
        using var postCollection = await client.PostEmptyAsync(
            $"/api/customer-collections/{collection.Id}/post");
        postCollection.EnsureSuccessStatusCode();
        var expense = await CreatePostedExpenseAsync(client, party.Id, project.Id, 500m);
        var payment = await CreateAndPostPaymentAsync(client, expense.Id, party.Id, account.Id, 200m);

        var accountSummary = await GetAsync<FinancialAccountSummaryResponse>(client,
            $"/api/financial-accounts/{account.Id}/summary");
        Assert.Equal(400m, accountSummary.TotalInflow);
        Assert.Equal(0m, accountSummary.TotalReversedInflow);
        Assert.Equal(200m, accountSummary.TotalOutflow);
        Assert.Equal(0m, accountSummary.TotalReversedOutflow);
        Assert.Equal(200m, accountSummary.NetMovementAmount);

        var supplierStatement = await GetAsync<PartyStatementResponse>(client,
            $"/api/parties/{party.Id}/statement");
        Assert.Equal(500m, supplierStatement.TotalDebit);
        Assert.Equal(200m, supplierStatement.TotalCredit);
        Assert.Equal(300m, supplierStatement.ClosingBalance);
        Assert.All(supplierStatement.Rows.Items, row => Assert.True(row.MovementType is
            FinancialMovementKind.SupplierExpenseLiability
            or FinancialMovementKind.SupplierPaymentSettlement));

        var customerStatement = await GetAsync<ReceivableStatementResponse>(client,
            $"/api/parties/{party.Id}/receivable-statement");
        Assert.Equal(600m, customerStatement.ClosingBalance);
        Assert.All(customerStatement.Rows.Items, row => Assert.True(row.MovementType is
            FinancialMovementKind.CustomerReceivable
            or FinancialMovementKind.CustomerCollectionSettlement));

        var cost = await GetAsync<ProjectCostSummaryResponse>(client,
            $"/api/projects/{project.Id}/cost-summary");
        Assert.Equal(500m, cost.NetProjectCost);
        var revenue = await GetAsync<ProjectRevenueSummaryResponse>(client,
            $"/api/projects/{project.Id}/revenue-summary");
        Assert.Equal(1_000m, revenue.NetReceivableAmount);
        Assert.Equal(600m, revenue.OutstandingAmount);

        using var reverseCollection = await client.PostEmptyAsync(
            $"/api/customer-collections/{collection.Id}/reverse");
        reverseCollection.EnsureSuccessStatusCode();
        using var reversePayment = await client.PostEmptyAsync($"/api/payments/{payment.Id}/reverse");
        reversePayment.EnsureSuccessStatusCode();

        accountSummary = await GetAsync<FinancialAccountSummaryResponse>(client,
            $"/api/financial-accounts/{account.Id}/summary");
        Assert.Equal(400m, accountSummary.TotalInflow);
        Assert.Equal(400m, accountSummary.TotalReversedInflow);
        Assert.Equal(200m, accountSummary.TotalOutflow);
        Assert.Equal(200m, accountSummary.TotalReversedOutflow);
        Assert.Equal(0m, accountSummary.NetMovementAmount);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();
        Assert.All(await db.FinancialMovements.AsNoTracking()
            .Where(x => x.PartyId == party.Id && (x.Kind == FinancialMovementKind.SupplierExpenseLiability
                || x.Kind == FinancialMovementKind.SupplierPaymentSettlement
                || x.Kind == FinancialMovementKind.SupplierPaymentSettlementReversal))
            .ToListAsync(TestContext.Current.CancellationToken),
            movement => Assert.Equal(FinancialPositionType.Payable, movement.PositionType));
        Assert.All(await db.FinancialMovements.AsNoTracking()
            .Where(x => x.PartyId == party.Id && (x.Kind == FinancialMovementKind.CustomerReceivable
                || x.Kind == FinancialMovementKind.CustomerCollectionSettlement
                || x.Kind == FinancialMovementKind.CustomerCollectionSettlementReversal))
            .ToListAsync(TestContext.Current.CancellationToken),
            movement => Assert.Equal(FinancialPositionType.Receivable, movement.PositionType));
    }

    [Fact]
    public async Task ArchivedCustomerAndProject_RemainReportable()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var customer = await CreateCustomerAsync(client);
        var project = await CreateProjectAsync(client, customer.Id);
        await CreateAndPostReceivableAsync(client, customer.Id, project.Id, 750m);

        using var archiveCustomer = await client.PostEmptyAsync($"/api/parties/{customer.Id}/archive");
        archiveCustomer.EnsureSuccessStatusCode();
        using var archiveProject = await client.PostEmptyAsync($"/api/projects/{project.Id}/archive");
        archiveProject.EnsureSuccessStatusCode();

        var statement = await GetAsync<ReceivableStatementResponse>(client,
            $"/api/parties/{customer.Id}/receivable-statement");
        var revenue = await GetAsync<ProjectRevenueSummaryResponse>(client,
            $"/api/projects/{project.Id}/revenue-summary");
        Assert.Equal(750m, statement.ClosingBalance);
        Assert.Equal(750m, revenue.NetReceivableAmount);
    }

    [Fact]
    public async Task CustomerFinance_DoesNotExposeDeleteRoutes()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var token = await client.GetAntiforgeryTokenAsync();
        using var receivableRequest = new HttpRequestMessage(
            HttpMethod.Delete, $"/api/customer-receivables/{Guid.CreateVersion7()}");
        receivableRequest.Headers.Add("X-CSRF-TOKEN", token);
        using var collectionRequest = new HttpRequestMessage(
            HttpMethod.Delete, $"/api/customer-collections/{Guid.CreateVersion7()}");
        collectionRequest.Headers.Add("X-CSRF-TOKEN", token);
        using var receivableDelete = await client.SendAsync(
            receivableRequest, TestContext.Current.CancellationToken);
        using var collectionDelete = await client.SendAsync(
            collectionRequest, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, receivableDelete.StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, collectionDelete.StatusCode);
    }

    private static async Task<CustomerReceivableResponse> CreateAndPostReceivableAsync(
        HttpClient client, Guid customerId, Guid? projectId, decimal amount)
    {
        using var create = await client.PostJsonAsync("/api/customer-receivables",
            new CustomerReceivableWriteRequest(customerId, projectId, new DateOnly(2026, 7, 30),
                new DateOnly(2026, 8, 30), "Progress billing", amount));
        create.EnsureSuccessStatusCode();
        var item = await create.ReadAsync<CustomerReceivableResponse>();
        using var update = await client.PutJsonAsync($"/api/customer-receivables/{item.Id}",
            new CustomerReceivableWriteRequest(customerId, projectId, new DateOnly(2026, 7, 30),
                new DateOnly(2026, 8, 30), "Updated progress billing", amount));
        update.EnsureSuccessStatusCode();
        using var post = await client.PostEmptyAsync($"/api/customer-receivables/{item.Id}/post");
        post.EnsureSuccessStatusCode();
        return await post.ReadAsync<CustomerReceivableResponse>();
    }

    private static async Task<CustomerCollectionResponse> CreateCollectionAsync(
        HttpClient client, Guid receivableId, Guid customerId, Guid accountId, decimal amount)
    {
        using var response = await client.PostJsonAsync("/api/customer-collections",
            new CustomerCollectionWriteRequest(receivableId, customerId, accountId,
                new DateOnly(2026, 7, 30), "Bank receipt", amount));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<CustomerCollectionResponse>();
    }

    private static async Task<PartyResponse> CreateCustomerAsync(HttpClient client)
        => await CreatePartyAsync(client, [PartyRole.Customer]);

    private static async Task<PartyResponse> CreatePartyAsync(
        HttpClient client, IReadOnlyList<PartyRole> roles)
    {
        using var response = await client.PostJsonAsync("/api/parties", new PartyWriteRequest(
            $"Finance party {Guid.NewGuid():N}"[..24], PartyKind.Organization, roles));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<PartyResponse>();
    }

    private static async Task<ProjectResponse> CreateProjectAsync(HttpClient client, Guid customerId)
    {
        using var response = await client.PostJsonAsync("/api/projects", new ProjectWriteRequest(
            $"REV-{Guid.NewGuid():N}"[..12], "Customer project", ProjectStatus.Active, customerId));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<ProjectResponse>();
    }

    private static async Task<FinancialAccountResponse> CreateAccountAsync(HttpClient client)
    {
        using var response = await client.PostJsonAsync("/api/financial-accounts",
            new FinancialAccountWriteRequest($"BANK-{Guid.NewGuid():N}"[..12], "Collections bank",
                FinancialAccountType.Bank));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<FinancialAccountResponse>();
    }

    private static async Task<ExpenseResponse> CreatePostedExpenseAsync(
        HttpClient client, Guid supplierId, Guid projectId, decimal amount)
    {
        using var create = await client.PostJsonAsync("/api/expenses", new ExpenseWriteRequest(
            supplierId, projectId, new DateOnly(2026, 7, 30), "Shared project cost", amount));
        create.EnsureSuccessStatusCode();
        var expense = await create.ReadAsync<ExpenseResponse>();
        using var post = await client.PostEmptyAsync($"/api/expenses/{expense.Id}/post");
        post.EnsureSuccessStatusCode();
        return await post.ReadAsync<ExpenseResponse>();
    }

    private static async Task<SupplierPaymentResponse> CreateAndPostPaymentAsync(
        HttpClient client, Guid expenseId, Guid supplierId, Guid accountId, decimal amount)
    {
        using var create = await client.PostJsonAsync("/api/payments", new SupplierPaymentWriteRequest(
            expenseId, supplierId, accountId, new DateOnly(2026, 7, 30), "Shared account payment", amount));
        create.EnsureSuccessStatusCode();
        var payment = await create.ReadAsync<SupplierPaymentResponse>();
        using var post = await client.PostEmptyAsync($"/api/payments/{payment.Id}/post");
        post.EnsureSuccessStatusCode();
        return await post.ReadAsync<SupplierPaymentResponse>();
    }

    private static async Task<T> GetAsync<T>(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<T>();
    }
}
