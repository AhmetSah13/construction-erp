using System.Net;
using ConstructionERP.Application.Finance;
using ConstructionERP.Application.Parties;
using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Parties;
using ConstructionERP.Infrastructure.Persistence;
using ConstructionERP.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConstructionERP.IntegrationTests;

/// <summary>
/// Supplier-finance reversal under concurrency, against a real PostgreSQL container.
/// </summary>
/// <remarks>
/// <para>
/// Expense reversal and payment reversal both decide their outcome inside the transaction,
/// under <c>SELECT … FOR UPDATE</c> on the target row, and are backed by the filtered unique
/// indexes on <c>ReversalOfExpenseId</c> and <c>ReversalOfPaymentId</c>. These tests prove the
/// invariants those mechanisms exist to protect: an expense is never left reversed while an
/// active payment still settles it, and money is never restored twice (ADR-007, ADR-008).
/// </para>
/// <para>
/// The racing requests are released from a barrier rather than merely started together, so the
/// overlap does not depend on scheduling luck or on a sleep. Which request wins is genuinely
/// undecided; every assertion below is on the invariant, not on a particular winner.
/// </para>
/// </remarks>
[Collection(ApiCollectionDefinition.Name)]
public sealed class SupplierFinanceReversalConcurrencyTests(PostgresDatabaseFixture database)
    : IAsyncLifetime
{
    private static readonly DateOnly OpeningDate = new(2026, 1, 1);
    private static readonly DateOnly OperationDate = new(2026, 7, 30);

    public async ValueTask InitializeAsync() => await database.ResetApplicationDataAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task ExpenseReversalRacingPaymentPost_NeverLeavesAnActivePaymentOnAReversedExpense()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var supplier = await CreateSupplierAsync(client);
        var account = await CreateAccountAsync(client);
        var expense = await PostExpenseAsync(client, supplier.Id, 100_000m);
        var draft = await CreatePaymentAsync(
            client, ExpensePayment(expense.Id, supplier.Id, account.Id, 40_000m));

        using var reverser = await factory.CreateAdministratorClientAsync();
        using var poster = await factory.CreateAdministratorClientAsync();

        var responses = await RaceAsync(
            () => reverser.PostEmptyAsync($"/api/expenses/{expense.Id}/reverse"),
            () => poster.PostEmptyAsync($"/api/payments/{draft.Id}/post"));

        using var reverseResponse = responses[0];
        using var postResponse = responses[1];

        // One of them serialized behind the other's lock and was refused on re-check. Both
        // succeeding is exactly the defect this guards.
        Assert.Single(responses, response => response.IsSuccessStatusCode);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();

        var stored = await db.Expenses.AsNoTracking()
            .SingleAsync(item => item.Id == expense.Id, TestContext.Current.CancellationToken);

        var activePayments = await db.SupplierPayments.AsNoTracking().CountAsync(
            payment => payment.ExpenseId == expense.Id
                && payment.Status == PaymentStatus.Posted
                && payment.ReversalOfPaymentId == null,
            TestContext.Current.CancellationToken);

        if (stored.Status == ExpenseStatus.Reversed)
        {
            Assert.Equal(0, activePayments);
        }
        else
        {
            Assert.Equal(ExpenseStatus.Posted, stored.Status);
            Assert.Equal(1, activePayments);
        }

        // Whichever lost, it wrote nothing at all.
        Assert.Equal(
            stored.Status == ExpenseStatus.Reversed ? 1 : 0,
            await db.Expenses.AsNoTracking().CountAsync(
                item => item.ReversalOfExpenseId == expense.Id,
                TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ConcurrentExpenseReversals_ProduceExactlyOneReversal()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var supplier = await CreateSupplierAsync(client);
        var expense = await PostExpenseAsync(client, supplier.Id, 100_000m);

        using var clientA = await factory.CreateAdministratorClientAsync();
        using var clientB = await factory.CreateAdministratorClientAsync();

        var responses = await RaceAsync(
            () => clientA.PostEmptyAsync($"/api/expenses/{expense.Id}/reverse"),
            () => clientB.PostEmptyAsync($"/api/expenses/{expense.Id}/reverse"));

        using var responseA = responses[0];
        using var responseB = responses[1];

        Assert.Single(responses, response => response.IsSuccessStatusCode);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();

        Assert.Equal(1, await db.Expenses.AsNoTracking().CountAsync(
            item => item.ReversalOfExpenseId == expense.Id,
            TestContext.Current.CancellationToken));

        // The reversal movement references the counter-record, not the original (ADR-010), so
        // it is counted by kind for this supplier rather than by the original's identifier.
        Assert.Equal(1, await db.FinancialMovements.AsNoTracking().CountAsync(
            movement => movement.PartyId == supplier.Id
                && movement.Kind == FinancialMovementKind.SupplierExpenseLiabilityReversal,
            TestContext.Current.CancellationToken));

        // Liability posted once and cancelled once: the supplier owes nothing, not a credit.
        var statement = await GetAsync<PartyStatementResponse>(
            client, $"/api/parties/{supplier.Id}/statement");
        Assert.Equal(0m, statement.ClosingBalance);
    }

    [Fact]
    public async Task ConcurrentReversalsOfAnExpensePayment_RestoreTheMoneyOnce()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var supplier = await CreateSupplierAsync(client);
        var account = await CreateAccountAsync(client);
        var expense = await PostExpenseAsync(client, supplier.Id, 100_000m);
        var payment = await PostPaymentAsync(
            client, ExpensePayment(expense.Id, supplier.Id, account.Id, 40_000m));

        using var clientA = await factory.CreateAdministratorClientAsync();
        using var clientB = await factory.CreateAdministratorClientAsync();

        var responses = await RaceAsync(
            () => clientA.PostEmptyAsync($"/api/payments/{payment.Id}/reverse"),
            () => clientB.PostEmptyAsync($"/api/payments/{payment.Id}/reverse"));

        using var responseA = responses[0];
        using var responseB = responses[1];

        Assert.Single(responses, response => response.IsSuccessStatusCode);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();

        Assert.Equal(1, await db.SupplierPayments.AsNoTracking().CountAsync(
            item => item.ReversalOfPaymentId == payment.Id,
            TestContext.Current.CancellationToken));

        Assert.Equal(1, await db.FinancialMovements.AsNoTracking().CountAsync(
            movement => movement.Kind == FinancialMovementKind.SupplierPaymentSettlementReversal,
            TestContext.Current.CancellationToken));

        // The expense is outstanding again — once, not twice.
        var settlement = await GetAsync<ExpenseSettlementSummary>(
            client, $"/api/expenses/{expense.Id}/settlement-summary");
        Assert.Equal(0m, settlement.PostedPaymentAmount);
        Assert.Equal(100_000m, settlement.RemainingAmount);

        // A second restoration would credit the account 40 000 it never held.
        var summary = await GetAsync<FinancialAccountSummaryResponse>(
            client, $"/api/financial-accounts/{account.Id}/summary");
        Assert.Equal(40_000m, summary.TotalOutflow);
        Assert.Equal(40_000m, summary.TotalReversedOutflow);
        Assert.Equal(0m, summary.DerivedSystemBalance);
    }

    [Fact]
    public async Task ConcurrentReversalsOfAnOpeningPayment_RestoreTheMoneyOnce()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var supplier = await CreateSupplierAsync(client);
        var account = await CreateAccountAsync(client);
        var opening = await PostOpeningAsync(client, supplier.Id, 100_000m);
        var payment = await PostPaymentAsync(
            client, OpeningPayment(opening.Id, supplier.Id, account.Id, 40_000m));

        using var clientA = await factory.CreateAdministratorClientAsync();
        using var clientB = await factory.CreateAdministratorClientAsync();

        var responses = await RaceAsync(
            () => clientA.PostEmptyAsync($"/api/payments/{payment.Id}/reverse"),
            () => clientB.PostEmptyAsync($"/api/payments/{payment.Id}/reverse"));

        using var responseA = responses[0];
        using var responseB = responses[1];

        Assert.Single(responses, response => response.IsSuccessStatusCode);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();

        Assert.Equal(1, await db.SupplierPayments.AsNoTracking().CountAsync(
            item => item.ReversalOfPaymentId == payment.Id,
            TestContext.Current.CancellationToken));

        Assert.Equal(1, await db.FinancialMovements.AsNoTracking().CountAsync(
            movement => movement.FinancialOpeningEntryId == opening.Id
                && movement.Kind == FinancialMovementKind.SupplierPaymentSettlementReversal,
            TestContext.Current.CancellationToken));

        var settlement = await GetAsync<OpeningEntrySettlementSummary>(
            client, $"/api/financial-opening-entries/{opening.Id}/settlement-summary");
        Assert.Equal(0m, settlement.PostedPaymentAmount);
        Assert.Equal(100_000m, settlement.RemainingAmount);

        var summary = await GetAsync<FinancialAccountSummaryResponse>(
            client, $"/api/financial-accounts/{account.Id}/summary");
        Assert.Equal(40_000m, summary.TotalOutflow);
        Assert.Equal(40_000m, summary.TotalReversedOutflow);
        Assert.Equal(0m, summary.DerivedSystemBalance);
    }

    [Fact]
    public async Task SequentialReversal_StillWorksAndRefusesASecondAttempt()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var supplier = await CreateSupplierAsync(client);
        var account = await CreateAccountAsync(client);
        var expense = await PostExpenseAsync(client, supplier.Id, 100_000m);
        var payment = await PostPaymentAsync(
            client, ExpensePayment(expense.Id, supplier.Id, account.Id, 40_000m));

        // The posted payment still blocks the expense, exactly as before this hotfix.
        using var blocked = await client.PostEmptyAsync($"/api/expenses/{expense.Id}/reverse");
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal("Expense has active payments.", (await blocked.ReadProblemAsync()).Title);

        using var reversePayment = await client.PostEmptyAsync($"/api/payments/{payment.Id}/reverse");
        Assert.Equal(HttpStatusCode.OK, reversePayment.StatusCode);
        Assert.Equal(
            PaymentStatus.Reversed,
            (await reversePayment.ReadAsync<SupplierPaymentResponse>()).Status);

        using var reverseAgain = await client.PostEmptyAsync($"/api/payments/{payment.Id}/reverse");
        Assert.Equal(HttpStatusCode.Conflict, reverseAgain.StatusCode);

        using var reverseExpense = await client.PostEmptyAsync($"/api/expenses/{expense.Id}/reverse");
        Assert.Equal(HttpStatusCode.OK, reverseExpense.StatusCode);
        Assert.Equal(
            ExpenseStatus.Reversed,
            (await reverseExpense.ReadAsync<ExpenseResponse>()).Status);

        using var reverseExpenseAgain = await client.PostEmptyAsync(
            $"/api/expenses/{expense.Id}/reverse");
        Assert.Equal(HttpStatusCode.Conflict, reverseExpenseAgain.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();

        Assert.Equal(1, await db.Expenses.AsNoTracking().CountAsync(
            item => item.ReversalOfExpenseId == expense.Id,
            TestContext.Current.CancellationToken));
        Assert.Equal(1, await db.SupplierPayments.AsNoTracking().CountAsync(
            item => item.ReversalOfPaymentId == payment.Id,
            TestContext.Current.CancellationToken));

        var statement = await GetAsync<PartyStatementResponse>(
            client, $"/api/parties/{supplier.Id}/statement");
        Assert.Equal(0m, statement.ClosingBalance);

        var summary = await GetAsync<FinancialAccountSummaryResponse>(
            client, $"/api/financial-accounts/{account.Id}/summary");
        Assert.Equal(0m, summary.DerivedSystemBalance);
    }

    // --------------------------------------------------------------------------- orchestration

    /// <summary>
    /// Runs the operations so they are genuinely in flight together: each task parks at a
    /// barrier, and none is released until every one of them has arrived. Nothing here sleeps,
    /// and the outcome is decided by PostgreSQL's row locks rather than by scheduling.
    /// </summary>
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
            // Yield first so the caller can finish starting every other task before this one
            // reports that it is waiting.
            await Task.Yield();
            arrival.SetResult();
            await release.Task;

            return await operation();
        }
    }

    // --------------------------------------------------------------------------------- helpers

    private static SupplierPaymentWriteRequest ExpensePayment(
        Guid expenseId, Guid supplierId, Guid accountId, decimal amount) =>
        new(expenseId, supplierId, accountId, OperationDate, "Expense settlement", amount);

    private static SupplierPaymentWriteRequest OpeningPayment(
        Guid openingEntryId, Guid supplierId, Guid accountId, decimal amount) =>
        new(null, supplierId, accountId, OperationDate, "Opening settlement", amount,
            Currencies.Try, openingEntryId);

    private static async Task<T> GetAsync<T>(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<T>();
    }

    private static async Task<FinancialOpeningEntryResponse> PostOpeningAsync(
        HttpClient client, Guid supplierId, decimal amount)
    {
        using var create = await client.PostJsonAsync(
            "/api/financial-opening-entries",
            new FinancialOpeningEntryWriteRequest(
                FinancialOpeningEntryType.SupplierPayable, supplierId, null, null, OpeningDate,
                "Supplier balance at onboarding", amount));
        create.EnsureSuccessStatusCode();
        var draft = await create.ReadAsync<FinancialOpeningEntryResponse>();

        using var post = await client.PostEmptyAsync(
            $"/api/financial-opening-entries/{draft.Id}/post");
        post.EnsureSuccessStatusCode();
        return await post.ReadAsync<FinancialOpeningEntryResponse>();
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

    private static async Task<ExpenseResponse> PostExpenseAsync(
        HttpClient client, Guid supplierId, decimal amount)
    {
        using var create = await client.PostJsonAsync(
            "/api/expenses",
            new ExpenseWriteRequest(supplierId, null, OperationDate, "Payable materials", amount));
        create.EnsureSuccessStatusCode();
        var expense = await create.ReadAsync<ExpenseResponse>();

        using var post = await client.PostEmptyAsync($"/api/expenses/{expense.Id}/post");
        post.EnsureSuccessStatusCode();
        return await post.ReadAsync<ExpenseResponse>();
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

    private static async Task<PartyResponse> CreateSupplierAsync(HttpClient client)
    {
        using var response = await client.PostJsonAsync(
            "/api/parties",
            new PartyWriteRequest(
                $"Supplier {Guid.NewGuid():N}"[..28], PartyKind.Organization, [PartyRole.Supplier]));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<PartyResponse>();
    }
}
