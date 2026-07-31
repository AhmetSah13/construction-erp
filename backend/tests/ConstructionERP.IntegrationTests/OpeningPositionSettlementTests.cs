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
/// Settling supplier opening payables with payments and customer opening receivables with
/// collections, against a real PostgreSQL container (ADR-010).
/// </summary>
[Collection(ApiCollectionDefinition.Name)]
public sealed class OpeningPositionSettlementTests(PostgresDatabaseFixture database) : IAsyncLifetime
{
    private const string OpeningRoute = "/api/financial-opening-entries";
    private static readonly DateOnly OpeningDate = new(2026, 1, 1);
    private static readonly DateOnly OperationDate = new(2026, 7, 30);

    public async ValueTask InitializeAsync() => await database.ResetApplicationDataAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    // ---------------------------------------------------------------- supplier opening payable

    [Fact]
    public async Task SupplierOpeningPayable_IsPartlySettledAndReflectedEverywhere()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var supplier = await CreatePartyAsync(client, [PartyRole.Supplier]);
        var project = await CreateProjectAsync(client, null);
        var account = await CreateAccountAsync(client);
        var entry = await PostOpeningAsync(client, SupplierOpening(supplier.Id, 100_000m, project.Id));

        var payment = await PostPaymentAsync(
            client, OpeningPayment(entry.Id, supplier.Id, account.Id, 40_000m));

        Assert.Equal(entry.Id, payment.SupplierOpeningEntryId);
        Assert.Equal(entry.OpeningNumber, payment.SupplierOpeningNumber);
        Assert.Null(payment.ExpenseId);

        var settlement = await GetAsync<OpeningEntrySettlementSummary>(
            client, $"{OpeningRoute}/{entry.Id}/settlement-summary");
        Assert.Equal(100_000m, settlement.OpeningAmount);
        Assert.Equal(40_000m, settlement.PostedPaymentAmount);
        Assert.Equal(0m, settlement.PostedCollectionAmount);
        Assert.Equal(60_000m, settlement.RemainingAmount);
        Assert.False(settlement.IsFullySettled);

        var statement = await GetAsync<PartyStatementResponse>(
            client, $"/api/parties/{supplier.Id}/statement");
        Assert.Equal(100_000m, statement.TotalDebit);
        Assert.Equal(40_000m, statement.TotalCredit);
        Assert.Equal(60_000m, statement.ClosingBalance);

        var accountSummary = await GetAsync<FinancialAccountSummaryResponse>(
            client, $"/api/financial-accounts/{account.Id}/summary");
        Assert.Equal(40_000m, accountSummary.TotalOutflow);
        Assert.Equal(-40_000m, accountSummary.DerivedSystemBalance);

        var cost = await GetAsync<ProjectCostSummaryResponse>(
            client, $"/api/projects/{project.Id}/cost-summary");
        Assert.Equal(0m, cost.NetProjectCost);
        Assert.Equal(0m, cost.PostedExpenseAmount);
        Assert.Equal(0m, cost.SupplierPaymentAmount);
        Assert.Equal(100_000m, cost.OpeningSupplierPayableAmount);
        Assert.Equal(40_000m, cost.OpeningSupplierPayableSettledAmount);
        Assert.Equal(60_000m, cost.OutstandingSupplierPosition);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();
        var movement = Assert.Single(await db.FinancialMovements.AsNoTracking()
            .Where(x => x.PaymentId == payment.Id)
            .ToListAsync(TestContext.Current.CancellationToken));
        Assert.Equal(FinancialMovementKind.SupplierPaymentSettlement, movement.Kind);
        Assert.Equal(FinancialPositionType.Payable, movement.PositionType);
        Assert.Equal(entry.Id, movement.FinancialOpeningEntryId);
        Assert.Equal(account.Id, movement.FinancialAccountId);
        Assert.Equal(supplier.Id, movement.PartyId);
        Assert.Equal(project.Id, movement.ProjectId);
        Assert.Null(movement.ExpenseId);
    }

    [Fact]
    public async Task SupplierOpeningPayable_AcceptsMultiplePartialPaymentsUpToTheOpeningAmount()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var supplier = await CreatePartyAsync(client, [PartyRole.Supplier]);
        var account = await CreateAccountAsync(client);
        var entry = await PostOpeningAsync(client, SupplierOpening(supplier.Id, 100_000m));

        await PostPaymentAsync(client, OpeningPayment(entry.Id, supplier.Id, account.Id, 40_000m));
        await PostPaymentAsync(client, OpeningPayment(entry.Id, supplier.Id, account.Id, 35_000m));
        await PostPaymentAsync(client, OpeningPayment(entry.Id, supplier.Id, account.Id, 25_000m));

        var settlement = await GetAsync<OpeningEntrySettlementSummary>(
            client, $"{OpeningRoute}/{entry.Id}/settlement-summary");
        Assert.Equal(100_000m, settlement.PostedPaymentAmount);
        Assert.Equal(0m, settlement.RemainingAmount);
        Assert.True(settlement.IsFullySettled);

        var statement = await GetAsync<PartyStatementResponse>(
            client, $"/api/parties/{supplier.Id}/statement");
        Assert.Equal(0m, statement.ClosingBalance);
    }

    [Fact]
    public async Task SupplierOpeningPayable_RefusesOverpayment()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var supplier = await CreatePartyAsync(client, [PartyRole.Supplier]);
        var account = await CreateAccountAsync(client);
        var entry = await PostOpeningAsync(client, SupplierOpening(supplier.Id, 100_000m));
        await PostPaymentAsync(client, OpeningPayment(entry.Id, supplier.Id, account.Id, 60_000m));

        using var create = await client.PostJsonAsync(
            "/api/payments", OpeningPayment(entry.Id, supplier.Id, account.Id, 60_000m));

        Assert.Equal(HttpStatusCode.Conflict, create.StatusCode);
        var problem = await create.ReadProblemAsync();
        Assert.Contains("40000", problem.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConcurrentPaymentsAgainstOneOpening_CannotOverpay()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var setup = await factory.CreateAdministratorClientAsync();
        var supplier = await CreatePartyAsync(setup, [PartyRole.Supplier]);
        var account = await CreateAccountAsync(setup);
        var entry = await PostOpeningAsync(setup, SupplierOpening(supplier.Id, 100_000m));
        var first = await CreatePaymentAsync(
            setup, OpeningPayment(entry.Id, supplier.Id, account.Id, 60_000m));
        var second = await CreatePaymentAsync(
            setup, OpeningPayment(entry.Id, supplier.Id, account.Id, 60_000m));
        using var clientA = await factory.CreateAdministratorClientAsync();
        using var clientB = await factory.CreateAdministratorClientAsync();

        var responses = await Task.WhenAll(
            clientA.PostEmptyAsync($"/api/payments/{first.Id}/post"),
            clientB.PostEmptyAsync($"/api/payments/{second.Id}/post"));
        using var responseA = responses[0];
        using var responseB = responses[1];

        Assert.Single(responses, response => response.IsSuccessStatusCode);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);

        var settlement = await GetAsync<OpeningEntrySettlementSummary>(
            setup, $"{OpeningRoute}/{entry.Id}/settlement-summary");
        Assert.Equal(60_000m, settlement.PostedPaymentAmount);
        Assert.Equal(40_000m, settlement.RemainingAmount);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();
        Assert.Single(await db.FinancialMovements.AsNoTracking()
            .Where(x => x.PaymentId == first.Id || x.PaymentId == second.Id)
            .ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task PaymentReversal_RestoresTheOutstandingOpeningPayable()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var supplier = await CreatePartyAsync(client, [PartyRole.Supplier]);
        var project = await CreateProjectAsync(client, null);
        var account = await CreateAccountAsync(client);
        var entry = await PostOpeningAsync(client, SupplierOpening(supplier.Id, 100_000m, project.Id));
        var payment = await PostPaymentAsync(
            client, OpeningPayment(entry.Id, supplier.Id, account.Id, 40_000m));

        using var reverse = await client.PostEmptyAsync($"/api/payments/{payment.Id}/reverse");
        reverse.EnsureSuccessStatusCode();

        var settlement = await GetAsync<OpeningEntrySettlementSummary>(
            client, $"{OpeningRoute}/{entry.Id}/settlement-summary");
        Assert.Equal(0m, settlement.PostedPaymentAmount);
        Assert.Equal(100_000m, settlement.RemainingAmount);

        var statement = await GetAsync<PartyStatementResponse>(
            client, $"/api/parties/{supplier.Id}/statement");
        Assert.Equal(100_000m, statement.ClosingBalance);

        var cost = await GetAsync<ProjectCostSummaryResponse>(
            client, $"/api/projects/{project.Id}/cost-summary");
        Assert.Equal(0m, cost.OpeningSupplierPayableSettledAmount);
        Assert.Equal(100_000m, cost.OutstandingSupplierPosition);
        Assert.Equal(0m, cost.NetProjectCost);

        var accountSummary = await GetAsync<FinancialAccountSummaryResponse>(
            client, $"/api/financial-accounts/{account.Id}/summary");
        Assert.Equal(40_000m, accountSummary.TotalOutflow);
        Assert.Equal(40_000m, accountSummary.TotalReversedOutflow);
        Assert.Equal(0m, accountSummary.DerivedSystemBalance);
    }

    [Fact]
    public async Task OpeningReversal_IsBlockedByAPostedPaymentAndAllowedAfterItsReversal()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var supplier = await CreatePartyAsync(client, [PartyRole.Supplier]);
        var account = await CreateAccountAsync(client);
        var entry = await PostOpeningAsync(client, SupplierOpening(supplier.Id, 100_000m));
        var payment = await PostPaymentAsync(
            client, OpeningPayment(entry.Id, supplier.Id, account.Id, 40_000m));

        using var blocked = await client.PostEmptyAsync($"{OpeningRoute}/{entry.Id}/reverse");

        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        var problem = await blocked.ReadProblemAsync();
        Assert.Contains("posted payments", problem.Detail, StringComparison.OrdinalIgnoreCase);

        // Nothing partial: no counter-entry, no reversal movement, no lifecycle change.
        await using (var blockedScope = factory.Services.CreateAsyncScope())
        {
            var db = blockedScope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();
            Assert.Equal(FinancialOpeningEntryStatus.Posted, (await db.FinancialOpeningEntries
                .AsNoTracking()
                .SingleAsync(x => x.Id == entry.Id, TestContext.Current.CancellationToken)).Status);
            Assert.False(await db.FinancialOpeningEntries.AsNoTracking().AnyAsync(
                x => x.ReversalOfOpeningEntryId == entry.Id, TestContext.Current.CancellationToken));
            Assert.False(await db.FinancialMovements.AsNoTracking().AnyAsync(
                x => x.Kind == FinancialMovementKind.SupplierOpeningPayableReversal,
                TestContext.Current.CancellationToken));
        }

        using var reversePayment = await client.PostEmptyAsync($"/api/payments/{payment.Id}/reverse");
        reversePayment.EnsureSuccessStatusCode();
        using var reverseOpening = await client.PostEmptyAsync($"{OpeningRoute}/{entry.Id}/reverse");
        reverseOpening.EnsureSuccessStatusCode();

        var statement = await GetAsync<PartyStatementResponse>(
            client, $"/api/parties/{supplier.Id}/statement");
        Assert.Equal(0m, statement.ClosingBalance);
    }

    [Fact]
    public async Task DraftPayment_DoesNotBlockOpeningReversal()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var supplier = await CreatePartyAsync(client, [PartyRole.Supplier]);
        var account = await CreateAccountAsync(client);
        var entry = await PostOpeningAsync(client, SupplierOpening(supplier.Id, 100_000m));
        var draft = await CreatePaymentAsync(
            client, OpeningPayment(entry.Id, supplier.Id, account.Id, 40_000m));

        using var reverse = await client.PostEmptyAsync($"{OpeningRoute}/{entry.Id}/reverse");

        reverse.EnsureSuccessStatusCode();
        var storedDraft = await GetAsync<SupplierPaymentResponse>(client, $"/api/payments/{draft.Id}");
        Assert.Equal(PaymentStatus.Draft, storedDraft.Status);

        // The draft can no longer be posted: its target is no longer an active opening.
        using var post = await client.PostEmptyAsync($"/api/payments/{draft.Id}/post");
        Assert.Equal(HttpStatusCode.BadRequest, post.StatusCode);
    }

    [Fact]
    public async Task ConcurrentPaymentPostAndOpeningReversal_RemainConsistent()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var setup = await factory.CreateAdministratorClientAsync();
        var supplier = await CreatePartyAsync(setup, [PartyRole.Supplier]);
        var account = await CreateAccountAsync(setup);
        var entry = await PostOpeningAsync(setup, SupplierOpening(supplier.Id, 100_000m));
        var payment = await CreatePaymentAsync(
            setup, OpeningPayment(entry.Id, supplier.Id, account.Id, 40_000m));
        using var clientA = await factory.CreateAdministratorClientAsync();
        using var clientB = await factory.CreateAdministratorClientAsync();

        var responses = await Task.WhenAll(
            clientA.PostEmptyAsync($"/api/payments/{payment.Id}/post"),
            clientB.PostEmptyAsync($"{OpeningRoute}/{entry.Id}/reverse"));
        using var postResponse = responses[0];
        using var reverseResponse = responses[1];

        Assert.Single(responses, response => response.IsSuccessStatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();
        var storedEntry = await db.FinancialOpeningEntries.AsNoTracking()
            .SingleAsync(x => x.Id == entry.Id, TestContext.Current.CancellationToken);
        var storedPayment = await db.SupplierPayments.AsNoTracking()
            .SingleAsync(x => x.Id == payment.Id, TestContext.Current.CancellationToken);
        var settlementMovements = await db.FinancialMovements.AsNoTracking()
            .CountAsync(x => x.PaymentId == payment.Id, TestContext.Current.CancellationToken);
        var counterEntries = await db.FinancialOpeningEntries.AsNoTracking()
            .CountAsync(x => x.ReversalOfOpeningEntryId == entry.Id, TestContext.Current.CancellationToken);

        if (storedEntry.Status == FinancialOpeningEntryStatus.Reversed)
        {
            Assert.Equal(PaymentStatus.Draft, storedPayment.Status);
            Assert.Equal(0, settlementMovements);
            Assert.Equal(1, counterEntries);
        }
        else
        {
            Assert.Equal(PaymentStatus.Posted, storedPayment.Status);
            Assert.Equal(1, settlementMovements);
            Assert.Equal(0, counterEntries);
        }
    }

    // ------------------------------------------------------------ customer opening receivable

    [Fact]
    public async Task CustomerOpeningReceivable_IsPartlySettledAndReflectedEverywhere()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var customer = await CreatePartyAsync(client, [PartyRole.Customer]);
        var project = await CreateProjectAsync(client, customer.Id);
        var account = await CreateAccountAsync(client);
        var entry = await PostOpeningAsync(client, CustomerOpening(customer.Id, 100_000m, project.Id));

        var collection = await PostCollectionAsync(
            client, OpeningCollection(entry.Id, customer.Id, account.Id, 40_000m));

        Assert.Equal(entry.Id, collection.CustomerOpeningEntryId);
        Assert.Equal(entry.OpeningNumber, collection.CustomerOpeningNumber);
        Assert.Null(collection.CustomerReceivableId);

        var settlement = await GetAsync<OpeningEntrySettlementSummary>(
            client, $"{OpeningRoute}/{entry.Id}/settlement-summary");
        Assert.Equal(100_000m, settlement.OpeningAmount);
        Assert.Equal(40_000m, settlement.PostedCollectionAmount);
        Assert.Equal(0m, settlement.PostedPaymentAmount);
        Assert.Equal(60_000m, settlement.RemainingAmount);
        Assert.False(settlement.IsFullySettled);

        var statement = await GetAsync<ReceivableStatementResponse>(
            client, $"/api/parties/{customer.Id}/receivable-statement");
        Assert.Equal(100_000m, statement.TotalReceivableIncrease);
        Assert.Equal(40_000m, statement.TotalCollections);
        Assert.Equal(60_000m, statement.ClosingBalance);

        var accountSummary = await GetAsync<FinancialAccountSummaryResponse>(
            client, $"/api/financial-accounts/{account.Id}/summary");
        Assert.Equal(40_000m, accountSummary.TotalInflow);
        Assert.Equal(40_000m, accountSummary.DerivedSystemBalance);

        var revenue = await GetAsync<ProjectRevenueSummaryResponse>(
            client, $"/api/projects/{project.Id}/revenue-summary");
        Assert.Equal(0m, revenue.NetReceivableAmount);
        Assert.Equal(0m, revenue.PostedReceivableAmount);
        Assert.Equal(0m, revenue.CollectedAmount);
        Assert.Equal(100_000m, revenue.OpeningCustomerReceivableAmount);
        Assert.Equal(40_000m, revenue.OpeningCustomerReceivableCollectedAmount);
        Assert.Equal(60_000m, revenue.OutstandingCustomerPosition);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();
        var movement = Assert.Single(await db.FinancialMovements.AsNoTracking()
            .Where(x => x.CustomerCollectionId == collection.Id)
            .ToListAsync(TestContext.Current.CancellationToken));
        Assert.Equal(FinancialMovementKind.CustomerCollectionSettlement, movement.Kind);
        Assert.Equal(FinancialPositionType.Receivable, movement.PositionType);
        Assert.Equal(entry.Id, movement.FinancialOpeningEntryId);
        Assert.Equal(account.Id, movement.FinancialAccountId);
        Assert.Equal(customer.Id, movement.PartyId);
        Assert.Equal(project.Id, movement.ProjectId);
        Assert.Null(movement.CustomerReceivableId);
    }

    [Fact]
    public async Task CustomerOpeningReceivable_AcceptsMultiplePartialCollections()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var customer = await CreatePartyAsync(client, [PartyRole.Customer]);
        var account = await CreateAccountAsync(client);
        var entry = await PostOpeningAsync(client, CustomerOpening(customer.Id, 100_000m));

        await PostCollectionAsync(client, OpeningCollection(entry.Id, customer.Id, account.Id, 40_000m));
        await PostCollectionAsync(client, OpeningCollection(entry.Id, customer.Id, account.Id, 60_000m));

        var settlement = await GetAsync<OpeningEntrySettlementSummary>(
            client, $"{OpeningRoute}/{entry.Id}/settlement-summary");
        Assert.Equal(100_000m, settlement.PostedCollectionAmount);
        Assert.Equal(0m, settlement.RemainingAmount);
        Assert.True(settlement.IsFullySettled);

        var statement = await GetAsync<ReceivableStatementResponse>(
            client, $"/api/parties/{customer.Id}/receivable-statement");
        Assert.Equal(0m, statement.ClosingBalance);
    }

    [Fact]
    public async Task CustomerOpeningReceivable_RefusesOverCollection()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var customer = await CreatePartyAsync(client, [PartyRole.Customer]);
        var account = await CreateAccountAsync(client);
        var entry = await PostOpeningAsync(client, CustomerOpening(customer.Id, 100_000m));
        await PostCollectionAsync(client, OpeningCollection(entry.Id, customer.Id, account.Id, 60_000m));

        using var create = await client.PostJsonAsync(
            "/api/customer-collections", OpeningCollection(entry.Id, customer.Id, account.Id, 60_000m));

        Assert.Equal(HttpStatusCode.Conflict, create.StatusCode);
    }

    [Fact]
    public async Task ConcurrentCollectionsAgainstOneOpening_CannotOvercollect()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var setup = await factory.CreateAdministratorClientAsync();
        var customer = await CreatePartyAsync(setup, [PartyRole.Customer]);
        var account = await CreateAccountAsync(setup);
        var entry = await PostOpeningAsync(setup, CustomerOpening(customer.Id, 100_000m));
        var first = await CreateCollectionAsync(
            setup, OpeningCollection(entry.Id, customer.Id, account.Id, 60_000m));
        var second = await CreateCollectionAsync(
            setup, OpeningCollection(entry.Id, customer.Id, account.Id, 60_000m));
        using var clientA = await factory.CreateAdministratorClientAsync();
        using var clientB = await factory.CreateAdministratorClientAsync();

        var responses = await Task.WhenAll(
            clientA.PostEmptyAsync($"/api/customer-collections/{first.Id}/post"),
            clientB.PostEmptyAsync($"/api/customer-collections/{second.Id}/post"));
        using var responseA = responses[0];
        using var responseB = responses[1];

        Assert.Single(responses, response => response.IsSuccessStatusCode);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);

        var settlement = await GetAsync<OpeningEntrySettlementSummary>(
            setup, $"{OpeningRoute}/{entry.Id}/settlement-summary");
        Assert.Equal(60_000m, settlement.PostedCollectionAmount);
        Assert.Equal(40_000m, settlement.RemainingAmount);
    }

    [Fact]
    public async Task CollectionReversal_RestoresTheOutstandingOpeningReceivable()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var customer = await CreatePartyAsync(client, [PartyRole.Customer]);
        var project = await CreateProjectAsync(client, customer.Id);
        var account = await CreateAccountAsync(client);
        var entry = await PostOpeningAsync(client, CustomerOpening(customer.Id, 100_000m, project.Id));
        var collection = await PostCollectionAsync(
            client, OpeningCollection(entry.Id, customer.Id, account.Id, 40_000m));

        using var reverse = await client.PostEmptyAsync(
            $"/api/customer-collections/{collection.Id}/reverse");
        reverse.EnsureSuccessStatusCode();

        var settlement = await GetAsync<OpeningEntrySettlementSummary>(
            client, $"{OpeningRoute}/{entry.Id}/settlement-summary");
        Assert.Equal(0m, settlement.PostedCollectionAmount);
        Assert.Equal(100_000m, settlement.RemainingAmount);

        var statement = await GetAsync<ReceivableStatementResponse>(
            client, $"/api/parties/{customer.Id}/receivable-statement");
        Assert.Equal(100_000m, statement.ClosingBalance);

        var revenue = await GetAsync<ProjectRevenueSummaryResponse>(
            client, $"/api/projects/{project.Id}/revenue-summary");
        Assert.Equal(0m, revenue.OpeningCustomerReceivableCollectedAmount);
        Assert.Equal(100_000m, revenue.OutstandingCustomerPosition);
        Assert.Equal(0m, revenue.NetReceivableAmount);

        var accountSummary = await GetAsync<FinancialAccountSummaryResponse>(
            client, $"/api/financial-accounts/{account.Id}/summary");
        Assert.Equal(40_000m, accountSummary.TotalInflow);
        Assert.Equal(40_000m, accountSummary.TotalReversedInflow);
        Assert.Equal(0m, accountSummary.DerivedSystemBalance);
    }

    [Fact]
    public async Task OpeningReversal_IsBlockedByAPostedCollectionAndAllowedAfterItsReversal()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var customer = await CreatePartyAsync(client, [PartyRole.Customer]);
        var account = await CreateAccountAsync(client);
        var entry = await PostOpeningAsync(client, CustomerOpening(customer.Id, 100_000m));
        var collection = await PostCollectionAsync(
            client, OpeningCollection(entry.Id, customer.Id, account.Id, 40_000m));

        using var blocked = await client.PostEmptyAsync($"{OpeningRoute}/{entry.Id}/reverse");
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        var problem = await blocked.ReadProblemAsync();
        Assert.Contains("posted collections", problem.Detail, StringComparison.OrdinalIgnoreCase);

        using var reverseCollection = await client.PostEmptyAsync(
            $"/api/customer-collections/{collection.Id}/reverse");
        reverseCollection.EnsureSuccessStatusCode();
        using var reverseOpening = await client.PostEmptyAsync($"{OpeningRoute}/{entry.Id}/reverse");
        reverseOpening.EnsureSuccessStatusCode();

        var statement = await GetAsync<ReceivableStatementResponse>(
            client, $"/api/parties/{customer.Id}/receivable-statement");
        Assert.Equal(0m, statement.ClosingBalance);
    }

    [Fact]
    public async Task DraftCollection_DoesNotBlockOpeningReversal()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var customer = await CreatePartyAsync(client, [PartyRole.Customer]);
        var account = await CreateAccountAsync(client);
        var entry = await PostOpeningAsync(client, CustomerOpening(customer.Id, 100_000m));
        var draft = await CreateCollectionAsync(
            client, OpeningCollection(entry.Id, customer.Id, account.Id, 40_000m));

        using var reverse = await client.PostEmptyAsync($"{OpeningRoute}/{entry.Id}/reverse");

        reverse.EnsureSuccessStatusCode();
        var stored = await GetAsync<CustomerCollectionResponse>(
            client, $"/api/customer-collections/{draft.Id}");
        Assert.Equal(CollectionStatus.Draft, stored.Status);
    }

    // ------------------------------------------------------------------------ target validation

    [Fact]
    public async Task Settlement_RequiresExactlyOneTarget()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var supplier = await CreatePartyAsync(client, [PartyRole.Supplier, PartyRole.Customer]);
        var account = await CreateAccountAsync(client);
        var entry = await PostOpeningAsync(client, SupplierOpening(supplier.Id, 100_000m));
        var expense = await PostExpenseAsync(client, supplier.Id, null, 50_000m);

        using var noTarget = await client.PostJsonAsync("/api/payments",
            new SupplierPaymentWriteRequest(null, supplier.Id, account.Id, OperationDate,
                "No target", 10_000m));
        using var bothTargets = await client.PostJsonAsync("/api/payments",
            new SupplierPaymentWriteRequest(expense.Id, supplier.Id, account.Id, OperationDate,
                "Both targets", 10_000m, Currencies.Try, entry.Id));
        using var noCollectionTarget = await client.PostJsonAsync("/api/customer-collections",
            new CustomerCollectionWriteRequest(null, supplier.Id, account.Id, OperationDate,
                "No target", 10_000m));

        Assert.All(
            new[] { noTarget, bothTargets, noCollectionTarget },
            response => Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode));
    }

    [Fact]
    public async Task AccountBalanceOpening_IsNotASettlementTarget()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var party = await CreatePartyAsync(client, [PartyRole.Supplier, PartyRole.Customer]);
        var account = await CreateAccountAsync(client);
        var accountOpening = await PostOpeningAsync(client, new FinancialOpeningEntryWriteRequest(
            FinancialOpeningEntryType.FinancialAccountBalance, null, account.Id, null, OpeningDate,
            "Account balance at onboarding", 50_000m));

        using var payment = await client.PostJsonAsync(
            "/api/payments", OpeningPayment(accountOpening.Id, party.Id, account.Id, 10_000m));
        using var collection = await client.PostJsonAsync("/api/customer-collections",
            OpeningCollection(accountOpening.Id, party.Id, account.Id, 10_000m));
        using var summary = await client.GetAsync(
            $"{OpeningRoute}/{accountOpening.Id}/settlement-summary",
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, payment.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, collection.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, summary.StatusCode);
        var problem = await summary.ReadProblemAsync();
        Assert.Contains("not a settlement target", problem.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Settlement_RefusesAMismatchedPartyOrTypeOrLifecycle()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var supplier = await CreatePartyAsync(client, [PartyRole.Supplier]);
        var otherSupplier = await CreatePartyAsync(client, [PartyRole.Supplier]);
        var customer = await CreatePartyAsync(client, [PartyRole.Customer]);
        var account = await CreateAccountAsync(client);
        var supplierOpening = await PostOpeningAsync(client, SupplierOpening(supplier.Id, 100_000m));
        var customerOpening = await PostOpeningAsync(client, CustomerOpening(customer.Id, 100_000m));
        var draftOpening = await CreateOpeningAsync(client, SupplierOpening(supplier.Id, 50_000m));

        using var wrongParty = await client.PostJsonAsync("/api/payments",
            OpeningPayment(supplierOpening.Id, otherSupplier.Id, account.Id, 10_000m));
        using var wrongType = await client.PostJsonAsync("/api/payments",
            OpeningPayment(customerOpening.Id, customer.Id, account.Id, 10_000m));
        using var draftTarget = await client.PostJsonAsync("/api/payments",
            OpeningPayment(draftOpening.Id, supplier.Id, account.Id, 10_000m));
        using var collectionWrongType = await client.PostJsonAsync("/api/customer-collections",
            OpeningCollection(supplierOpening.Id, supplier.Id, account.Id, 10_000m));

        Assert.All(
            new[] { wrongParty, wrongType, draftTarget, collectionWrongType },
            response => Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode));
    }

    [Fact]
    public async Task PaymentsList_FiltersByOpeningTargetAndExposesAuthoritativeIds()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var supplier = await CreatePartyAsync(client, [PartyRole.Supplier]);
        var account = await CreateAccountAsync(client);
        var entry = await PostOpeningAsync(client, SupplierOpening(supplier.Id, 100_000m));
        var expense = await PostExpenseAsync(client, supplier.Id, null, 50_000m);
        await PostPaymentAsync(client, OpeningPayment(entry.Id, supplier.Id, account.Id, 40_000m));
        await PostPaymentAsync(client, new SupplierPaymentWriteRequest(
            expense.Id, supplier.Id, account.Id, OperationDate, "Expense payment", 20_000m));

        var all = await GetAsync<PagedResult<SupplierPaymentResponse>>(client, "/api/payments");
        var byOpening = await GetAsync<PagedResult<SupplierPaymentResponse>>(
            client, $"/api/payments?supplierOpeningEntryId={entry.Id}");
        var byExpense = await GetAsync<PagedResult<SupplierPaymentResponse>>(
            client, $"/api/payments?expenseId={expense.Id}");

        Assert.Equal(2, all.TotalCount);
        Assert.Equal(1, byOpening.TotalCount);
        Assert.Equal(entry.Id, byOpening.Items[0].SupplierOpeningEntryId);
        Assert.Null(byOpening.Items[0].ExpenseId);
        Assert.Equal(1, byExpense.TotalCount);
        Assert.Equal(expense.Id, byExpense.Items[0].ExpenseId);
        Assert.Null(byExpense.Items[0].SupplierOpeningEntryId);
    }

    [Fact]
    public async Task ExpenseAndOpeningSettlement_StayIndependent()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var supplier = await CreatePartyAsync(client, [PartyRole.Supplier]);
        var project = await CreateProjectAsync(client, null);
        var account = await CreateAccountAsync(client);
        var entry = await PostOpeningAsync(client, SupplierOpening(supplier.Id, 100_000m, project.Id));
        var expense = await PostExpenseAsync(client, supplier.Id, project.Id, 50_000m);
        await PostPaymentAsync(client, OpeningPayment(entry.Id, supplier.Id, account.Id, 40_000m));
        await PostPaymentAsync(client, new SupplierPaymentWriteRequest(
            expense.Id, supplier.Id, account.Id, OperationDate, "Expense payment", 20_000m));

        // Paying the opening leaves the expense fully outstanding, and vice versa.
        var expenseSettlement = await GetAsync<ExpenseSettlementSummary>(
            client, $"/api/expenses/{expense.Id}/settlement-summary");
        Assert.Equal(20_000m, expenseSettlement.PostedPaymentAmount);
        Assert.Equal(30_000m, expenseSettlement.RemainingAmount);

        var openingSettlement = await GetAsync<OpeningEntrySettlementSummary>(
            client, $"{OpeningRoute}/{entry.Id}/settlement-summary");
        Assert.Equal(40_000m, openingSettlement.PostedPaymentAmount);
        Assert.Equal(60_000m, openingSettlement.RemainingAmount);

        var cost = await GetAsync<ProjectCostSummaryResponse>(
            client, $"/api/projects/{project.Id}/cost-summary");
        Assert.Equal(50_000m, cost.NetProjectCost);
        Assert.Equal(20_000m, cost.SupplierPaymentAmount);
        Assert.Equal(100_000m, cost.OpeningSupplierPayableAmount);
        Assert.Equal(40_000m, cost.OpeningSupplierPayableSettledAmount);
        Assert.Equal(90_000m, cost.OutstandingSupplierPosition);

        var statement = await GetAsync<PartyStatementResponse>(
            client, $"/api/parties/{supplier.Id}/statement");
        Assert.Equal(150_000m, statement.TotalDebit);
        Assert.Equal(60_000m, statement.TotalCredit);
        Assert.Equal(90_000m, statement.ClosingBalance);
    }

    // ------------------------------------------------------------------------------- helpers

    private static FinancialOpeningEntryWriteRequest SupplierOpening(
        Guid partyId, decimal amount, Guid? projectId = null) =>
        new(FinancialOpeningEntryType.SupplierPayable, partyId, null, projectId, OpeningDate,
            "Supplier balance at onboarding", amount);

    private static FinancialOpeningEntryWriteRequest CustomerOpening(
        Guid partyId, decimal amount, Guid? projectId = null) =>
        new(FinancialOpeningEntryType.CustomerReceivable, partyId, null, projectId, OpeningDate,
            "Customer balance at onboarding", amount);

    private static SupplierPaymentWriteRequest OpeningPayment(
        Guid openingEntryId, Guid supplierId, Guid accountId, decimal amount) =>
        new(null, supplierId, accountId, OperationDate, "Opening settlement", amount,
            Currencies.Try, openingEntryId);

    private static CustomerCollectionWriteRequest OpeningCollection(
        Guid openingEntryId, Guid customerId, Guid accountId, decimal amount) =>
        new(null, customerId, accountId, OperationDate, "Opening receipt", amount,
            Currencies.Try, openingEntryId);

    private static async Task<FinancialOpeningEntryResponse> CreateOpeningAsync(
        HttpClient client, FinancialOpeningEntryWriteRequest request)
    {
        using var response = await client.PostJsonAsync(OpeningRoute, request);
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<FinancialOpeningEntryResponse>();
    }

    private static async Task<FinancialOpeningEntryResponse> PostOpeningAsync(
        HttpClient client, FinancialOpeningEntryWriteRequest request)
    {
        var draft = await CreateOpeningAsync(client, request);
        using var response = await client.PostEmptyAsync($"{OpeningRoute}/{draft.Id}/post");
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<FinancialOpeningEntryResponse>();
    }

    private static async Task<SupplierPaymentResponse> CreatePaymentAsync(
        HttpClient client, SupplierPaymentWriteRequest request)
    {
        using var response = await client.PostJsonAsync("/api/payments", request);
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<SupplierPaymentResponse>();
    }

    private static async Task<SupplierPaymentResponse> PostPaymentAsync(
        HttpClient client, SupplierPaymentWriteRequest request)
    {
        var draft = await CreatePaymentAsync(client, request);
        using var response = await client.PostEmptyAsync($"/api/payments/{draft.Id}/post");
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<SupplierPaymentResponse>();
    }

    private static async Task<CustomerCollectionResponse> CreateCollectionAsync(
        HttpClient client, CustomerCollectionWriteRequest request)
    {
        using var response = await client.PostJsonAsync("/api/customer-collections", request);
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<CustomerCollectionResponse>();
    }

    private static async Task<CustomerCollectionResponse> PostCollectionAsync(
        HttpClient client, CustomerCollectionWriteRequest request)
    {
        var draft = await CreateCollectionAsync(client, request);
        using var response = await client.PostEmptyAsync(
            $"/api/customer-collections/{draft.Id}/post");
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<CustomerCollectionResponse>();
    }

    private static async Task<ExpenseResponse> PostExpenseAsync(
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

    private static async Task<PartyResponse> CreatePartyAsync(
        HttpClient client, IReadOnlyList<PartyRole> roles)
    {
        using var response = await client.PostJsonAsync("/api/parties", new PartyWriteRequest(
            $"Settlement party {Guid.NewGuid():N}"[..28], PartyKind.Organization, roles));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<PartyResponse>();
    }

    private static async Task<ProjectResponse> CreateProjectAsync(HttpClient client, Guid? customerId)
    {
        using var response = await client.PostJsonAsync("/api/projects", new ProjectWriteRequest(
            $"SET-{Guid.NewGuid():N}"[..12], "Settlement project", ProjectStatus.Active, customerId));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<ProjectResponse>();
    }

    private static async Task<FinancialAccountResponse> CreateAccountAsync(HttpClient client)
    {
        using var response = await client.PostJsonAsync("/api/financial-accounts",
            new FinancialAccountWriteRequest($"BANK-{Guid.NewGuid():N}"[..12], "Settlement bank",
                FinancialAccountType.Bank));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<FinancialAccountResponse>();
    }

    private static async Task<T> GetAsync<T>(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<T>();
    }
}
