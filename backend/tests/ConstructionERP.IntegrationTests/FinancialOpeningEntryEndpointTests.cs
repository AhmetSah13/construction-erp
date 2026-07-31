using System.Net;
using ConstructionERP.Application.Common;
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

/// <summary>
/// Financial onboarding against a real PostgreSQL container: lifecycle, atomicity, the one
/// active account opening per account and currency, and how openings reach every read model.
/// </summary>
[Collection(ApiCollectionDefinition.Name)]
public sealed class FinancialOpeningEntryEndpointTests(PostgresDatabaseFixture database)
    : IAsyncLifetime
{
    private const string Route = "/api/financial-opening-entries";
    private static readonly DateOnly OpeningDate = new(2026, 1, 1);
    private static readonly DateOnly OperationDate = new(2026, 7, 30);

    public async ValueTask InitializeAsync() => await database.ResetApplicationDataAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task EveryOpeningEntryEndpoint_RejectsUnauthenticatedRequests()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = factory.CreateClient();
        var id = Guid.CreateVersion7();
        var body = SupplierRequest(Guid.CreateVersion7(), 100_000m);

        using var list = await client.GetAsync(Route, TestContext.Current.CancellationToken);
        using var read = await client.GetAsync($"{Route}/{id}", TestContext.Current.CancellationToken);
        using var create = await client.PostJsonAsync(Route, body);
        using var update = await client.PutJsonAsync($"{Route}/{id}", body);
        using var post = await client.PostEmptyAsync($"{Route}/{id}/post");
        using var reverse = await client.PostEmptyAsync($"{Route}/{id}/reverse");

        Assert.All(
            new[] { list, read, create, update, post, reverse },
            response => Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode));
    }

    [Fact]
    public async Task OpeningEntries_DoNotExposeADeleteRoute()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var token = await client.GetAntiforgeryTokenAsync();
        using var request = new HttpRequestMessage(
            HttpMethod.Delete, $"{Route}/{Guid.CreateVersion7()}");
        request.Headers.Add("X-CSRF-TOKEN", token);
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    [Fact]
    public async Task SupplierOpeningPosting_AppendsExactlyOnePayableMovementAndFreezesTheEntry()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var supplier = await CreatePartyAsync(client, [PartyRole.Supplier]);
        var entry = await PostAsync(client, SupplierRequest(supplier.Id, 100_000m));

        Assert.Equal(FinancialOpeningEntryStatus.Posted, entry.Status);
        Assert.NotNull(entry.PostedAtUtc);

        using var postAgain = await client.PostEmptyAsync($"{Route}/{entry.Id}/post");
        Assert.Equal(HttpStatusCode.Conflict, postAgain.StatusCode);

        using var update = await client.PutJsonAsync(
            $"{Route}/{entry.Id}", SupplierRequest(supplier.Id, 1m));
        Assert.Equal(HttpStatusCode.Conflict, update.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();
        var movement = Assert.Single(await MovementsForAsync(db, entry.Id));

        Assert.Equal(FinancialPositionType.Payable, movement.PositionType);
        Assert.Equal(FinancialMovementKind.SupplierOpeningPayable, movement.Kind);
        Assert.Equal(100_000m, movement.SignedAmount);
        Assert.Equal(supplier.Id, movement.PartyId);
        Assert.Null(movement.FinancialAccountId);
    }

    [Fact]
    public async Task CustomerOpeningPosting_AppendsExactlyOneReceivableMovement()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var customer = await CreatePartyAsync(client, [PartyRole.Customer]);

        var entry = await PostAsync(client, CustomerRequest(customer.Id, 100_000m));

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();
        var movement = Assert.Single(await MovementsForAsync(db, entry.Id));

        Assert.Equal(FinancialPositionType.Receivable, movement.PositionType);
        Assert.Equal(FinancialMovementKind.CustomerOpeningReceivable, movement.Kind);
        Assert.Equal(100_000m, movement.SignedAmount);
    }

    [Theory]
    [InlineData(50_000)]
    [InlineData(-25_000)]
    public async Task AccountOpeningPosting_AppendsExactlyOneAccountMovementWithNoParty(decimal amount)
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var account = await CreateAccountAsync(client);

        var entry = await PostAsync(client, AccountRequest(account.Id, amount));

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();
        var movement = Assert.Single(await MovementsForAsync(db, entry.Id));

        Assert.Equal(FinancialPositionType.Account, movement.PositionType);
        Assert.Equal(FinancialMovementKind.FinancialAccountOpeningBalance, movement.Kind);
        Assert.Equal(amount, movement.SignedAmount);
        Assert.Equal(account.Id, movement.FinancialAccountId);
        Assert.Null(movement.PartyId);
    }

    [Fact]
    public async Task ConcurrentPostsOfOneEntry_AppendOnlyOneMovement()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var setup = await factory.CreateAdministratorClientAsync();
        var supplier = await CreatePartyAsync(setup, [PartyRole.Supplier]);
        var draft = await CreateAsync(setup, SupplierRequest(supplier.Id, 100_000m));
        using var clientA = await factory.CreateAdministratorClientAsync();
        using var clientB = await factory.CreateAdministratorClientAsync();

        var responses = await Task.WhenAll(
            clientA.PostEmptyAsync($"{Route}/{draft.Id}/post"),
            clientB.PostEmptyAsync($"{Route}/{draft.Id}/post"));
        using var responseA = responses[0];
        using var responseB = responses[1];

        Assert.Single(responses, response => response.IsSuccessStatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();
        Assert.Single(await MovementsForAsync(db, draft.Id));
    }

    [Theory]
    [InlineData(FinancialOpeningEntryType.SupplierPayable,
        FinancialMovementKind.SupplierOpeningPayableReversal)]
    [InlineData(FinancialOpeningEntryType.CustomerReceivable,
        FinancialMovementKind.CustomerOpeningReceivableReversal)]
    [InlineData(FinancialOpeningEntryType.FinancialAccountBalance,
        FinancialMovementKind.FinancialAccountOpeningBalanceReversal)]
    public async Task Reversal_CreatesOneCounterRecordAndOneOppositeMovement(
        FinancialOpeningEntryType type,
        FinancialMovementKind expectedKind)
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var entry = await PostAsync(client, await RequestForTypeAsync(client, type, 100_000m));

        using var reverse = await client.PostEmptyAsync($"{Route}/{entry.Id}/reverse");
        reverse.EnsureSuccessStatusCode();
        using var reverseAgain = await client.PostEmptyAsync($"{Route}/{entry.Id}/reverse");

        Assert.Equal(HttpStatusCode.Conflict, reverseAgain.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();
        var original = await db.FinancialOpeningEntries.AsNoTracking()
            .SingleAsync(item => item.Id == entry.Id, TestContext.Current.CancellationToken);
        var counter = Assert.Single(await db.FinancialOpeningEntries.AsNoTracking()
            .Where(item => item.ReversalOfOpeningEntryId == entry.Id)
            .ToListAsync(TestContext.Current.CancellationToken));
        var reversalMovement = Assert.Single(await MovementsForAsync(db, counter.Id));

        Assert.Equal(FinancialOpeningEntryStatus.Reversed, original.Status);
        Assert.NotNull(original.ReversedAtUtc);
        Assert.Equal(FinancialOpeningEntryStatus.Posted, counter.Status);
        Assert.Equal(expectedKind, reversalMovement.Kind);
        Assert.Equal(-100_000m, reversalMovement.SignedAmount);

        // The counter-record cannot itself be reversed.
        using var reverseCounter = await client.PostEmptyAsync($"{Route}/{counter.Id}/reverse");
        Assert.Equal(HttpStatusCode.Conflict, reverseCounter.StatusCode);
    }

    [Fact]
    public async Task ConcurrentReversals_LeaveNoPartialCounterRecordOrMovement()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var setup = await factory.CreateAdministratorClientAsync();
        var supplier = await CreatePartyAsync(setup, [PartyRole.Supplier]);
        var entry = await PostAsync(setup, SupplierRequest(supplier.Id, 100_000m));
        using var clientA = await factory.CreateAdministratorClientAsync();
        using var clientB = await factory.CreateAdministratorClientAsync();

        var responses = await Task.WhenAll(
            clientA.PostEmptyAsync($"{Route}/{entry.Id}/reverse"),
            clientB.PostEmptyAsync($"{Route}/{entry.Id}/reverse"));
        using var responseA = responses[0];
        using var responseB = responses[1];

        Assert.Single(responses, response => response.IsSuccessStatusCode);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();
        Assert.Equal(1, await db.FinancialOpeningEntries.AsNoTracking().CountAsync(
            item => item.ReversalOfOpeningEntryId == entry.Id,
            TestContext.Current.CancellationToken));
        Assert.Equal(1, await db.FinancialMovements.AsNoTracking().CountAsync(
            movement => movement.Kind == FinancialMovementKind.SupplierOpeningPayableReversal,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task FailedReversal_LeavesNoCounterRecordAndNoMovement()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var supplier = await CreatePartyAsync(client, [PartyRole.Supplier]);
        var draft = await CreateAsync(client, SupplierRequest(supplier.Id, 100_000m));

        using var reverse = await client.PostEmptyAsync($"{Route}/{draft.Id}/reverse");

        Assert.Equal(HttpStatusCode.Conflict, reverse.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();
        Assert.Equal(FinancialOpeningEntryStatus.Draft, (await db.FinancialOpeningEntries
            .AsNoTracking()
            .SingleAsync(item => item.Id == draft.Id, TestContext.Current.CancellationToken)).Status);
        Assert.False(await db.FinancialOpeningEntries.AsNoTracking().AnyAsync(
            item => item.ReversalOfOpeningEntryId == draft.Id,
            TestContext.Current.CancellationToken));
        Assert.False(await db.FinancialMovements.AsNoTracking().AnyAsync(
            movement => movement.FinancialOpeningEntryId != null,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AccountOpening_AllowsOneActivePostedOpeningAndRefusesASecond()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var account = await CreateAccountAsync(client);
        var first = await PostAsync(client, AccountRequest(account.Id, 50_000m));
        var second = await CreateAsync(client, AccountRequest(account.Id, 60_000m));

        using var blocked = await client.PostEmptyAsync($"{Route}/{second.Id}/post");

        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        var problem = await blocked.ReadProblemAsync();
        Assert.Contains("active posted opening", problem.Detail, StringComparison.OrdinalIgnoreCase);

        // Correction is reverse-then-post, and the replacement is accepted afterwards.
        using var reverse = await client.PostEmptyAsync($"{Route}/{first.Id}/reverse");
        reverse.EnsureSuccessStatusCode();
        using var retry = await client.PostEmptyAsync($"{Route}/{second.Id}/post");
        retry.EnsureSuccessStatusCode();

        var summary = await GetAsync<FinancialAccountSummaryResponse>(
            client, $"/api/financial-accounts/{account.Id}/summary");
        Assert.Equal(60_000m, summary.OpeningBalanceAmount);
        Assert.Equal(60_000m, summary.DerivedSystemBalance);
    }

    [Fact]
    public async Task ConcurrentAccountOpeningPosts_CannotCreateTwoActiveOpenings()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var setup = await factory.CreateAdministratorClientAsync();
        var account = await CreateAccountAsync(setup);
        var first = await CreateAsync(setup, AccountRequest(account.Id, 50_000m));
        var second = await CreateAsync(setup, AccountRequest(account.Id, 60_000m));
        using var clientA = await factory.CreateAdministratorClientAsync();
        using var clientB = await factory.CreateAdministratorClientAsync();

        var responses = await Task.WhenAll(
            clientA.PostEmptyAsync($"{Route}/{first.Id}/post"),
            clientB.PostEmptyAsync($"{Route}/{second.Id}/post"));
        using var responseA = responses[0];
        using var responseB = responses[1];

        Assert.Single(responses, response => response.IsSuccessStatusCode);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();
        var stored = await db.FinancialOpeningEntries.AsNoTracking()
            .Where(item => item.FinancialAccountId == account.Id)
            .ToListAsync(TestContext.Current.CancellationToken);

        Assert.Single(stored, item => item.Status == FinancialOpeningEntryStatus.Posted);
        Assert.Single(stored, item => item.Status == FinancialOpeningEntryStatus.Draft);
        Assert.Single(await db.FinancialMovements.AsNoTracking()
            .Where(movement => movement.FinancialAccountId == account.Id)
            .ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DraftAccountOpenings_DoNotCountAsActiveOpenings()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var account = await CreateAccountAsync(client);
        await CreateAsync(client, AccountRequest(account.Id, 10_000m));
        await CreateAsync(client, AccountRequest(account.Id, 20_000m));
        var third = await CreateAsync(client, AccountRequest(account.Id, 30_000m));

        using var post = await client.PostEmptyAsync($"{Route}/{third.Id}/post");

        post.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task SupplierOpening_DrivesTheSupplierStatementAndSurvivesArchival()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var supplier = await CreatePartyAsync(client, [PartyRole.Supplier]);
        var project = await CreateProjectAsync(client, null);
        var entry = await PostAsync(client, SupplierRequest(supplier.Id, 100_000m, project.Id));

        var statement = await GetAsync<PartyStatementResponse>(
            client, $"/api/parties/{supplier.Id}/statement");

        Assert.Equal(100_000m, statement.ClosingBalance);
        Assert.Equal(100_000m, statement.TotalDebit);
        var row = Assert.Single(statement.Rows.Items);
        Assert.Equal(FinancialMovementKind.SupplierOpeningPayable, row.MovementType);
        Assert.Equal(entry.OpeningNumber, row.ReferenceNumber);
        Assert.Equal("Opening balance", row.MovementLabel);
        Assert.Equal(entry.Id, row.FinancialOpeningEntryId);
        Assert.Equal(100_000m, row.Debit);

        // Project filtering keeps the opening in its project and out of every other.
        var filtered = await GetAsync<PartyStatementResponse>(
            client, $"/api/parties/{supplier.Id}/statement?projectId={project.Id}");
        var otherProject = await CreateProjectAsync(client, null);
        var excluded = await GetAsync<PartyStatementResponse>(
            client, $"/api/parties/{supplier.Id}/statement?projectId={otherProject.Id}");
        Assert.Equal(100_000m, filtered.ClosingBalance);
        Assert.Equal(0m, excluded.ClosingBalance);

        // Dated before the period, it becomes the opening balance instead of a row.
        var later = await GetAsync<PartyStatementResponse>(
            client, $"/api/parties/{supplier.Id}/statement?fromDate=2026-06-01");
        Assert.Equal(100_000m, later.OpeningBalance);
        Assert.Equal(100_000m, later.ClosingBalance);
        Assert.Empty(later.Rows.Items);

        using var archiveParty = await client.PostEmptyAsync($"/api/parties/{supplier.Id}/archive");
        archiveParty.EnsureSuccessStatusCode();
        using var archiveProject = await client.PostEmptyAsync($"/api/projects/{project.Id}/archive");
        archiveProject.EnsureSuccessStatusCode();

        var archived = await GetAsync<PartyStatementResponse>(
            client, $"/api/parties/{supplier.Id}/statement");
        Assert.Equal(100_000m, archived.ClosingBalance);
    }

    [Fact]
    public async Task SupplierOpeningReversal_RemovesTheOpeningPosition()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var supplier = await CreatePartyAsync(client, [PartyRole.Supplier]);
        var entry = await PostAsync(client, SupplierRequest(supplier.Id, 100_000m));

        using var reverse = await client.PostEmptyAsync($"{Route}/{entry.Id}/reverse");
        reverse.EnsureSuccessStatusCode();

        var statement = await GetAsync<PartyStatementResponse>(
            client, $"/api/parties/{supplier.Id}/statement");

        Assert.Equal(0m, statement.ClosingBalance);
        Assert.Equal(2, statement.Rows.TotalCount);
    }

    [Fact]
    public async Task SupplierOpening_CoexistsWithExpensesAndPaymentsOnOneStatement()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var supplier = await CreatePartyAsync(client, [PartyRole.Supplier]);
        var account = await CreateAccountAsync(client);
        await PostAsync(client, SupplierRequest(supplier.Id, 100_000m));
        var expense = await CreatePostedExpenseAsync(client, supplier.Id, null, 40_000m);
        await CreateAndPostPaymentAsync(client, expense.Id, supplier.Id, account.Id, 40_000m);

        var statement = await GetAsync<PartyStatementResponse>(
            client, $"/api/parties/{supplier.Id}/statement");

        // Opening 100,000 + expense 40,000 − payment 40,000. The opening is neither hidden by
        // the expense join nor altered by the settlement.
        Assert.Equal(140_000m, statement.TotalDebit);
        Assert.Equal(40_000m, statement.TotalCredit);
        Assert.Equal(100_000m, statement.ClosingBalance);
        Assert.Equal(3, statement.Rows.TotalCount);
        Assert.Contains(statement.Rows.Items, row =>
            row.MovementType == FinancialMovementKind.SupplierOpeningPayable);
    }

    [Fact]
    public async Task CustomerOpening_DrivesTheReceivableStatementAndSurvivesArchival()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var customer = await CreatePartyAsync(client, [PartyRole.Customer]);
        var project = await CreateProjectAsync(client, customer.Id);
        var entry = await PostAsync(client, CustomerRequest(customer.Id, 100_000m, project.Id));

        var statement = await GetAsync<ReceivableStatementResponse>(
            client, $"/api/parties/{customer.Id}/receivable-statement");

        Assert.Equal(100_000m, statement.ClosingBalance);
        Assert.Equal(100_000m, statement.TotalReceivableIncrease);
        var row = Assert.Single(statement.Rows.Items);
        Assert.Equal(FinancialMovementKind.CustomerOpeningReceivable, row.MovementType);
        Assert.Equal(entry.OpeningNumber, row.ReferenceNumber);
        Assert.Equal("Opening balance", row.MovementLabel);
        Assert.Equal(entry.Id, row.FinancialOpeningEntryId);

        var otherProject = await CreateProjectAsync(client, customer.Id);
        var filtered = await GetAsync<ReceivableStatementResponse>(
            client, $"/api/parties/{customer.Id}/receivable-statement?projectId={project.Id}");
        var excluded = await GetAsync<ReceivableStatementResponse>(
            client, $"/api/parties/{customer.Id}/receivable-statement?projectId={otherProject.Id}");
        Assert.Equal(100_000m, filtered.ClosingBalance);
        Assert.Equal(0m, excluded.ClosingBalance);

        var later = await GetAsync<ReceivableStatementResponse>(
            client, $"/api/parties/{customer.Id}/receivable-statement?fromDate=2026-06-01");
        Assert.Equal(100_000m, later.OpeningBalance);
        Assert.Equal(100_000m, later.ClosingBalance);
        Assert.Empty(later.Rows.Items);

        using var archiveParty = await client.PostEmptyAsync($"/api/parties/{customer.Id}/archive");
        archiveParty.EnsureSuccessStatusCode();
        using var archiveProject = await client.PostEmptyAsync($"/api/projects/{project.Id}/archive");
        archiveProject.EnsureSuccessStatusCode();

        var archived = await GetAsync<ReceivableStatementResponse>(
            client, $"/api/parties/{customer.Id}/receivable-statement");
        Assert.Equal(100_000m, archived.ClosingBalance);
    }

    [Fact]
    public async Task CustomerOpeningWithCollection_NetsCorrectlyAndReversesCleanly()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var customer = await CreatePartyAsync(client, [PartyRole.Customer]);
        var account = await CreateAccountAsync(client);
        var entry = await PostAsync(client, CustomerRequest(customer.Id, 100_000m));
        var receivable = await CreateAndPostReceivableAsync(client, customer.Id, null, 40_000m);
        await CreateAndPostCollectionAsync(client, receivable.Id, customer.Id, account.Id, 40_000m);

        var statement = await GetAsync<ReceivableStatementResponse>(
            client, $"/api/parties/{customer.Id}/receivable-statement");
        Assert.Equal(140_000m, statement.TotalReceivableIncrease);
        Assert.Equal(40_000m, statement.TotalCollections);
        Assert.Equal(100_000m, statement.ClosingBalance);

        using var reverse = await client.PostEmptyAsync($"{Route}/{entry.Id}/reverse");
        reverse.EnsureSuccessStatusCode();

        statement = await GetAsync<ReceivableStatementResponse>(
            client, $"/api/parties/{customer.Id}/receivable-statement");
        Assert.Equal(0m, statement.ClosingBalance);
    }

    [Fact]
    public async Task AccountOpeningAndSupplierPayment_ProduceTheDerivedSystemBalance()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var supplier = await CreatePartyAsync(client, [PartyRole.Supplier]);
        var account = await CreateAccountAsync(client);
        var entry = await PostAsync(client, AccountRequest(account.Id, 50_000m));
        var expense = await CreatePostedExpenseAsync(client, supplier.Id, null, 10_000m);
        await CreateAndPostPaymentAsync(client, expense.Id, supplier.Id, account.Id, 10_000m);

        var summary = await GetAsync<FinancialAccountSummaryResponse>(
            client, $"/api/financial-accounts/{account.Id}/summary");

        Assert.Equal(50_000m, summary.OpeningBalanceAmount);
        Assert.Equal(0m, summary.TotalInflow);
        Assert.Equal(10_000m, summary.TotalOutflow);
        Assert.Equal(0m, summary.TotalReversedOutflow);

        // The established operational figure is untouched by the opening.
        Assert.Equal(-10_000m, summary.NetMovementAmount);
        Assert.Equal(40_000m, summary.DerivedSystemBalance);

        var movements = await GetAsync<FinancialAccountMovementListResponse>(
            client, $"/api/financial-accounts/{account.Id}/movements");
        var openingRow = Assert.Single(
            movements.Rows.Items,
            row => row.MovementType == FinancialMovementKind.FinancialAccountOpeningBalance);
        Assert.Equal(entry.Id, openingRow.FinancialOpeningEntryId);
        Assert.Equal(50_000m, openingRow.SignedAmount);
        Assert.Equal(0m, openingRow.Inflow);
        Assert.Equal(0m, openingRow.Outflow);
        Assert.Null(openingRow.PartyId);
    }

    [Fact]
    public async Task AccountOpeningAndCustomerCollection_ProduceTheDerivedSystemBalance()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var customer = await CreatePartyAsync(client, [PartyRole.Customer]);
        var account = await CreateAccountAsync(client);
        await PostAsync(client, AccountRequest(account.Id, 50_000m));
        var receivable = await CreateAndPostReceivableAsync(client, customer.Id, null, 20_000m);
        await CreateAndPostCollectionAsync(client, receivable.Id, customer.Id, account.Id, 20_000m);

        var summary = await GetAsync<FinancialAccountSummaryResponse>(
            client, $"/api/financial-accounts/{account.Id}/summary");

        Assert.Equal(50_000m, summary.OpeningBalanceAmount);
        Assert.Equal(20_000m, summary.TotalInflow);
        Assert.Equal(0m, summary.TotalOutflow);
        Assert.Equal(20_000m, summary.NetMovementAmount);
        Assert.Equal(70_000m, summary.DerivedSystemBalance);
    }

    [Fact]
    public async Task NegativeAccountOpening_IsCalculatedCorrectlyAndReversesToZero()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var customer = await CreatePartyAsync(client, [PartyRole.Customer]);
        var account = await CreateAccountAsync(client);
        var entry = await PostAsync(client, AccountRequest(account.Id, -25_000m));
        var receivable = await CreateAndPostReceivableAsync(client, customer.Id, null, 10_000m);
        await CreateAndPostCollectionAsync(client, receivable.Id, customer.Id, account.Id, 10_000m);

        var summary = await GetAsync<FinancialAccountSummaryResponse>(
            client, $"/api/financial-accounts/{account.Id}/summary");
        Assert.Equal(-25_000m, summary.OpeningBalanceAmount);
        Assert.Equal(-15_000m, summary.DerivedSystemBalance);

        using var reverse = await client.PostEmptyAsync($"{Route}/{entry.Id}/reverse");
        reverse.EnsureSuccessStatusCode();

        summary = await GetAsync<FinancialAccountSummaryResponse>(
            client, $"/api/financial-accounts/{account.Id}/summary");
        Assert.Equal(0m, summary.OpeningBalanceAmount);
        Assert.Equal(10_000m, summary.TotalInflow);
        Assert.Equal(10_000m, summary.NetMovementAmount);
        Assert.Equal(10_000m, summary.DerivedSystemBalance);
    }

    [Fact]
    public async Task OpeningPositions_NeverLeakBetweenSupplierCustomerAndAccountReports()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var party = await CreatePartyAsync(client, [PartyRole.Supplier, PartyRole.Customer]);
        var project = await CreateProjectAsync(client, party.Id);
        var account = await CreateAccountAsync(client);
        await PostAsync(client, SupplierRequest(party.Id, 100_000m, project.Id));
        await PostAsync(client, CustomerRequest(party.Id, 70_000m, project.Id));
        await PostAsync(client, AccountRequest(account.Id, 50_000m));

        var supplierStatement = await GetAsync<PartyStatementResponse>(
            client, $"/api/parties/{party.Id}/statement");
        var customerStatement = await GetAsync<ReceivableStatementResponse>(
            client, $"/api/parties/{party.Id}/receivable-statement");

        // The account-only opening has no party at all; a customer opening is not a payable and
        // a supplier opening is not a receivable.
        Assert.Equal(100_000m, supplierStatement.ClosingBalance);
        Assert.All(supplierStatement.Rows.Items, row => Assert.Equal(
            FinancialMovementKind.SupplierOpeningPayable, row.MovementType));
        Assert.Equal(70_000m, customerStatement.ClosingBalance);
        Assert.All(customerStatement.Rows.Items, row => Assert.Equal(
            FinancialMovementKind.CustomerOpeningReceivable, row.MovementType));

        var cost = await GetAsync<ProjectCostSummaryResponse>(
            client, $"/api/projects/{project.Id}/cost-summary");
        var revenue = await GetAsync<ProjectRevenueSummaryResponse>(
            client, $"/api/projects/{project.Id}/revenue-summary");

        // Opening debt is not a new project expense; opening receivable is not new revenue.
        Assert.Equal(0m, cost.PostedExpenseAmount);
        Assert.Equal(0m, cost.NetProjectCost);
        Assert.Equal(0, cost.PostedExpenseCount);
        Assert.Equal(100_000m, cost.OpeningSupplierPayableAmount);
        Assert.Equal(100_000m, cost.OutstandingSupplierPosition);
        Assert.Equal(0m, revenue.PostedReceivableAmount);
        Assert.Equal(0m, revenue.NetReceivableAmount);
        Assert.Equal(0m, revenue.OutstandingAmount);
        Assert.Equal(70_000m, revenue.OpeningCustomerReceivableAmount);
        Assert.Equal(70_000m, revenue.OutstandingCustomerPosition);
    }

    [Fact]
    public async Task ProjectPositions_CombineOpeningsWithPostedActivityWithoutChangingCostOrRevenue()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var party = await CreatePartyAsync(client, [PartyRole.Supplier, PartyRole.Customer]);
        var project = await CreateProjectAsync(client, party.Id);
        var account = await CreateAccountAsync(client);
        await PostAsync(client, SupplierRequest(party.Id, 100_000m, project.Id));
        await PostAsync(client, CustomerRequest(party.Id, 70_000m, project.Id));
        var expense = await CreatePostedExpenseAsync(client, party.Id, project.Id, 30_000m);
        await CreateAndPostPaymentAsync(client, expense.Id, party.Id, account.Id, 10_000m);
        var receivable = await CreateAndPostReceivableAsync(client, party.Id, project.Id, 20_000m);
        await CreateAndPostCollectionAsync(client, receivable.Id, party.Id, account.Id, 5_000m);

        var cost = await GetAsync<ProjectCostSummaryResponse>(
            client, $"/api/projects/{project.Id}/cost-summary");
        var revenue = await GetAsync<ProjectRevenueSummaryResponse>(
            client, $"/api/projects/{project.Id}/revenue-summary");

        Assert.Equal(30_000m, cost.PostedExpenseAmount);
        Assert.Equal(30_000m, cost.NetProjectCost);
        Assert.Equal(10_000m, cost.SupplierPaymentAmount);
        Assert.Equal(100_000m, cost.OpeningSupplierPayableAmount);
        Assert.Equal(120_000m, cost.OutstandingSupplierPosition);

        Assert.Equal(20_000m, revenue.PostedReceivableAmount);
        Assert.Equal(20_000m, revenue.NetReceivableAmount);
        Assert.Equal(15_000m, revenue.OutstandingAmount);
        Assert.Equal(70_000m, revenue.OpeningCustomerReceivableAmount);
        Assert.Equal(85_000m, revenue.OutstandingCustomerPosition);
    }

    [Fact]
    public async Task ListFilters_NarrowByTypeTargetStatusDateAndSearch()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var supplier = await CreatePartyAsync(client, [PartyRole.Supplier]);
        var customer = await CreatePartyAsync(client, [PartyRole.Customer]);
        var project = await CreateProjectAsync(client, customer.Id);
        var account = await CreateAccountAsync(client);
        var posted = await PostAsync(client, SupplierRequest(supplier.Id, 100_000m, project.Id));
        await CreateAsync(client, CustomerRequest(customer.Id, 70_000m));
        await CreateAsync(client, AccountRequest(account.Id, 50_000m));

        Assert.Equal(3, (await ListAsync(client, string.Empty)).TotalCount);
        Assert.Equal(1, (await ListAsync(client, "?type=SupplierPayable")).TotalCount);
        Assert.Equal(1, (await ListAsync(client, $"?partyId={customer.Id}")).TotalCount);
        Assert.Equal(1, (await ListAsync(client, $"?financialAccountId={account.Id}")).TotalCount);
        Assert.Equal(1, (await ListAsync(client, $"?projectId={project.Id}")).TotalCount);
        Assert.Equal(1, (await ListAsync(client, "?status=Posted")).TotalCount);
        Assert.Equal(2, (await ListAsync(client, "?status=Draft")).TotalCount);
        Assert.Equal(3, (await ListAsync(client, "?fromDate=2026-01-01&toDate=2026-01-01")).TotalCount);
        Assert.Equal(0, (await ListAsync(client, "?fromDate=2026-02-01")).TotalCount);
        Assert.Equal(1, (await ListAsync(client, $"?search={posted.OpeningNumber}")).TotalCount);
        Assert.Equal(3, (await ListAsync(client, "?search=onboarding")).TotalCount);
    }

    [Fact]
    public async Task InvalidTargetCombinations_ReturnValidationProblemDetails()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var supplier = await CreatePartyAsync(client, [PartyRole.Supplier]);
        var account = await CreateAccountAsync(client);

        using var supplierWithAccount = await client.PostJsonAsync(Route, new FinancialOpeningEntryWriteRequest(
            FinancialOpeningEntryType.SupplierPayable, supplier.Id, account.Id, null, OpeningDate,
            "Invalid", 100m));
        using var accountWithParty = await client.PostJsonAsync(Route, new FinancialOpeningEntryWriteRequest(
            FinancialOpeningEntryType.FinancialAccountBalance, supplier.Id, account.Id, null,
            OpeningDate, "Invalid", 100m));
        using var zeroAccount = await client.PostJsonAsync(Route, AccountRequest(account.Id, 0m));
        using var negativeSupplier = await client.PostJsonAsync(
            Route, SupplierRequest(supplier.Id, -100m));
        using var missingParty = await client.PostJsonAsync(Route, new FinancialOpeningEntryWriteRequest(
            FinancialOpeningEntryType.SupplierPayable, null, null, null, OpeningDate, "Invalid", 100m));

        Assert.All(
            new[] { supplierWithAccount, accountWithParty, zeroAccount, negativeSupplier, missingParty },
            response => Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode));
        var problem = await zeroAccount.ReadProblemAsync();
        Assert.NotNull(problem.Errors);
    }

    [Fact]
    public async Task UnknownEntry_ReturnsNotFoundProblemDetails()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var id = Guid.CreateVersion7();

        using var read = await client.GetAsync($"{Route}/{id}", TestContext.Current.CancellationToken);
        using var post = await client.PostEmptyAsync($"{Route}/{id}/post");
        using var reverse = await client.PostEmptyAsync($"{Route}/{id}/reverse");

        Assert.All(
            new[] { read, post, reverse },
            response => Assert.Equal(HttpStatusCode.NotFound, response.StatusCode));
        var problem = await read.ReadProblemAsync();
        Assert.Equal((int)HttpStatusCode.NotFound, problem.Status);
    }

    [Fact]
    public async Task Draft_MayBeUpdatedBeforePosting()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var supplier = await CreatePartyAsync(client, [PartyRole.Supplier]);
        var draft = await CreateAsync(client, SupplierRequest(supplier.Id, 100_000m));

        using var update = await client.PutJsonAsync(
            $"{Route}/{draft.Id}", SupplierRequest(supplier.Id, 75_000m));
        update.EnsureSuccessStatusCode();
        var updated = await update.ReadAsync<FinancialOpeningEntryResponse>();

        Assert.Equal(75_000m, updated.Amount);
        Assert.Equal(FinancialOpeningEntryStatus.Draft, updated.Status);
        Assert.Equal(draft.OpeningNumber, updated.OpeningNumber);

        // A draft has no financial effect at all.
        var statement = await GetAsync<PartyStatementResponse>(
            client, $"/api/parties/{supplier.Id}/statement");
        Assert.Equal(0m, statement.ClosingBalance);
    }

    private static FinancialOpeningEntryWriteRequest SupplierRequest(
        Guid partyId, decimal amount, Guid? projectId = null) =>
        new(FinancialOpeningEntryType.SupplierPayable, partyId, null, projectId, OpeningDate,
            "Supplier balance at onboarding", amount);

    private static FinancialOpeningEntryWriteRequest CustomerRequest(
        Guid partyId, decimal amount, Guid? projectId = null) =>
        new(FinancialOpeningEntryType.CustomerReceivable, partyId, null, projectId, OpeningDate,
            "Customer balance at onboarding", amount);

    private static FinancialOpeningEntryWriteRequest AccountRequest(Guid accountId, decimal amount) =>
        new(FinancialOpeningEntryType.FinancialAccountBalance, null, accountId, null, OpeningDate,
            "Account balance at onboarding", amount);

    private static async Task<FinancialOpeningEntryWriteRequest> RequestForTypeAsync(
        HttpClient client, FinancialOpeningEntryType type, decimal amount) => type switch
        {
            FinancialOpeningEntryType.SupplierPayable => SupplierRequest(
                (await CreatePartyAsync(client, [PartyRole.Supplier])).Id, amount),
            FinancialOpeningEntryType.CustomerReceivable => CustomerRequest(
                (await CreatePartyAsync(client, [PartyRole.Customer])).Id, amount),
            _ => AccountRequest((await CreateAccountAsync(client)).Id, amount),
        };

    private static async Task<FinancialOpeningEntryResponse> CreateAsync(
        HttpClient client, FinancialOpeningEntryWriteRequest request)
    {
        using var response = await client.PostJsonAsync(Route, request);
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<FinancialOpeningEntryResponse>();
    }

    private static async Task<FinancialOpeningEntryResponse> PostAsync(
        HttpClient client, FinancialOpeningEntryWriteRequest request)
    {
        var draft = await CreateAsync(client, request);
        using var response = await client.PostEmptyAsync($"{Route}/{draft.Id}/post");
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<FinancialOpeningEntryResponse>();
    }

    private static Task<PagedResult<FinancialOpeningEntryResponse>> ListAsync(
        HttpClient client, string query) =>
        GetAsync<PagedResult<FinancialOpeningEntryResponse>>(client, Route + query);

    private static Task<List<FinancialMovement>> MovementsForAsync(
        ConstructionErpDbContext db, Guid openingEntryId) =>
        db.FinancialMovements.AsNoTracking()
            .Where(movement => movement.FinancialOpeningEntryId == openingEntryId)
            .ToListAsync(TestContext.Current.CancellationToken);

    private static async Task<PartyResponse> CreatePartyAsync(
        HttpClient client, IReadOnlyList<PartyRole> roles)
    {
        using var response = await client.PostJsonAsync("/api/parties", new PartyWriteRequest(
            $"Onboarding party {Guid.NewGuid():N}"[..28], PartyKind.Organization, roles));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<PartyResponse>();
    }

    private static async Task<ProjectResponse> CreateProjectAsync(HttpClient client, Guid? customerId)
    {
        using var response = await client.PostJsonAsync("/api/projects", new ProjectWriteRequest(
            $"OPN-{Guid.NewGuid():N}"[..12], "Onboarding project", ProjectStatus.Active, customerId));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<ProjectResponse>();
    }

    private static async Task<FinancialAccountResponse> CreateAccountAsync(HttpClient client)
    {
        using var response = await client.PostJsonAsync("/api/financial-accounts",
            new FinancialAccountWriteRequest($"BANK-{Guid.NewGuid():N}"[..12], "Onboarding bank",
                FinancialAccountType.Bank));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<FinancialAccountResponse>();
    }

    private static async Task<ExpenseResponse> CreatePostedExpenseAsync(
        HttpClient client, Guid supplierId, Guid? projectId, decimal amount)
    {
        using var create = await client.PostJsonAsync("/api/expenses", new ExpenseWriteRequest(
            supplierId, projectId, OperationDate, "Project cost", amount));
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
            expenseId, supplierId, accountId, OperationDate, "Supplier payment", amount));
        create.EnsureSuccessStatusCode();
        var payment = await create.ReadAsync<SupplierPaymentResponse>();
        using var post = await client.PostEmptyAsync($"/api/payments/{payment.Id}/post");
        post.EnsureSuccessStatusCode();
        return await post.ReadAsync<SupplierPaymentResponse>();
    }

    private static async Task<CustomerReceivableResponse> CreateAndPostReceivableAsync(
        HttpClient client, Guid customerId, Guid? projectId, decimal amount)
    {
        using var create = await client.PostJsonAsync("/api/customer-receivables",
            new CustomerReceivableWriteRequest(customerId, projectId, OperationDate, null,
                "Progress billing", amount));
        create.EnsureSuccessStatusCode();
        var receivable = await create.ReadAsync<CustomerReceivableResponse>();
        using var post = await client.PostEmptyAsync($"/api/customer-receivables/{receivable.Id}/post");
        post.EnsureSuccessStatusCode();
        return await post.ReadAsync<CustomerReceivableResponse>();
    }

    private static async Task<CustomerCollectionResponse> CreateAndPostCollectionAsync(
        HttpClient client, Guid receivableId, Guid customerId, Guid accountId, decimal amount)
    {
        using var create = await client.PostJsonAsync("/api/customer-collections",
            new CustomerCollectionWriteRequest(receivableId, customerId, accountId, OperationDate,
                "Bank receipt", amount));
        create.EnsureSuccessStatusCode();
        var collection = await create.ReadAsync<CustomerCollectionResponse>();
        using var post = await client.PostEmptyAsync($"/api/customer-collections/{collection.Id}/post");
        post.EnsureSuccessStatusCode();
        return await post.ReadAsync<CustomerCollectionResponse>();
    }

    private static async Task<T> GetAsync<T>(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<T>();
    }
}
