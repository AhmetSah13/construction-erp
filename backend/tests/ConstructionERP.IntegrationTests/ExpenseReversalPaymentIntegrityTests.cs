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

/// <summary>
/// Expense reversal must wait until every posted, non-reversed supplier payment is reversed.
/// </summary>
[Collection(ApiCollectionDefinition.Name)]
public sealed class ExpenseReversalPaymentIntegrityTests(PostgresDatabaseFixture database) : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await database.ResetApplicationDataAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task UnpaidPostedExpense_CanBeReversed()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var context = await CreatePayableContextAsync(client, expenseAmount: 100_000m);

        using var reverse = await client.PostEmptyAsync($"/api/expenses/{context.Expense.Id}/reverse");

        Assert.Equal(HttpStatusCode.OK, reverse.StatusCode);
        Assert.Equal(ExpenseStatus.Reversed, (await reverse.ReadAsync<ExpenseResponse>()).Status);
    }

    [Fact]
    public async Task PartiallyPaidExpense_CannotBeReversed()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var context = await CreatePayableContextAsync(client, expenseAmount: 100_000m);
        await PostPaymentAsync(client, context, 40_000m);

        using var reverse = await client.PostEmptyAsync($"/api/expenses/{context.Expense.Id}/reverse");

        Assert.Equal(HttpStatusCode.Conflict, reverse.StatusCode);
        var problem = await reverse.ReadProblemAsync();
        Assert.Equal("Expense has active payments.", problem.Title);
        Assert.Contains("Reverse those payments", problem.Detail ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FullyPaidExpense_CannotBeReversed()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var context = await CreatePayableContextAsync(client, expenseAmount: 100_000m);
        await PostPaymentAsync(client, context, 100_000m);

        using var reverse = await client.PostEmptyAsync($"/api/expenses/{context.Expense.Id}/reverse");

        Assert.Equal(HttpStatusCode.Conflict, reverse.StatusCode);
        Assert.Equal("Expense has active payments.", (await reverse.ReadProblemAsync()).Title);
    }

    [Fact]
    public async Task DraftPayment_DoesNotBlockExpenseReversal()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var context = await CreatePayableContextAsync(client, expenseAmount: 100_000m);
        await CreateDraftPaymentAsync(client, context, 40_000m);

        using var reverse = await client.PostEmptyAsync($"/api/expenses/{context.Expense.Id}/reverse");

        Assert.Equal(HttpStatusCode.OK, reverse.StatusCode);
        Assert.Equal(ExpenseStatus.Reversed, (await reverse.ReadAsync<ExpenseResponse>()).Status);
    }

    [Fact]
    public async Task AfterPostedPaymentsAreReversed_ExpenseCanBeReversed()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var context = await CreatePayableContextAsync(client, expenseAmount: 100_000m);
        var payment = await PostPaymentAsync(client, context, 40_000m);

        using var blocked = await client.PostEmptyAsync($"/api/expenses/{context.Expense.Id}/reverse");
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);

        using var reversePayment = await client.PostEmptyAsync($"/api/payments/{payment.Id}/reverse");
        Assert.Equal(HttpStatusCode.OK, reversePayment.StatusCode);

        using var reverseExpense = await client.PostEmptyAsync($"/api/expenses/{context.Expense.Id}/reverse");
        Assert.Equal(HttpStatusCode.OK, reverseExpense.StatusCode);
        Assert.Equal(
            ExpenseStatus.Reversed,
            (await reverseExpense.ReadAsync<ExpenseResponse>()).Status);
    }

    [Fact]
    public async Task BlockedExpenseReversal_CreatesNoReversalExpenseAndNoMovement()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var context = await CreatePayableContextAsync(client, expenseAmount: 100_000m);
        await PostPaymentAsync(client, context, 40_000m);

        await using var beforeScope = factory.Services.CreateAsyncScope();
        var beforeDb = beforeScope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();
        var expenseCountBefore = await beforeDb.Expenses.CountAsync(TestContext.Current.CancellationToken);
        var movementCountBefore = await beforeDb.FinancialMovements.CountAsync(
            TestContext.Current.CancellationToken);

        using var reverse = await client.PostEmptyAsync($"/api/expenses/{context.Expense.Id}/reverse");
        Assert.Equal(HttpStatusCode.Conflict, reverse.StatusCode);

        await using var afterScope = factory.Services.CreateAsyncScope();
        var afterDb = afterScope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();

        Assert.Equal(
            expenseCountBefore,
            await afterDb.Expenses.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(
            movementCountBefore,
            await afterDb.FinancialMovements.CountAsync(TestContext.Current.CancellationToken));

        var expense = await afterDb.Expenses
            .AsNoTracking()
            .SingleAsync(item => item.Id == context.Expense.Id, TestContext.Current.CancellationToken);

        Assert.Equal(ExpenseStatus.Posted, expense.Status);
        Assert.Null(expense.ReversedAtUtc);
        Assert.False(
            await afterDb.Expenses.AnyAsync(
                item => item.ReversalOfExpenseId == context.Expense.Id,
                TestContext.Current.CancellationToken));
        Assert.False(
            await afterDb.FinancialMovements.AnyAsync(
                movement => movement.Kind == FinancialMovementKind.SupplierExpenseLiabilityReversal,
                TestContext.Current.CancellationToken));
    }

    private sealed record PayableContext(
        PartyResponse Supplier,
        ExpenseResponse Expense,
        FinancialAccountResponse Account);

    private static async Task<PayableContext> CreatePayableContextAsync(
        HttpClient client,
        decimal expenseAmount)
    {
        var supplier = await CreateSupplierAsync(client);
        var account = await CreateAccountAsync(client);
        var expense = await CreatePostedExpenseAsync(client, supplier.Id, expenseAmount);
        return new PayableContext(supplier, expense, account);
    }

    private static async Task<SupplierPaymentResponse> PostPaymentAsync(
        HttpClient client,
        PayableContext context,
        decimal amount)
    {
        var draft = await CreateDraftPaymentAsync(client, context, amount);
        using var post = await client.PostEmptyAsync($"/api/payments/{draft.Id}/post");
        post.EnsureSuccessStatusCode();
        return await post.ReadAsync<SupplierPaymentResponse>();
    }

    private static async Task<SupplierPaymentResponse> CreateDraftPaymentAsync(
        HttpClient client,
        PayableContext context,
        decimal amount)
    {
        using var response = await client.PostJsonAsync(
            "/api/payments",
            new SupplierPaymentWriteRequest(
                context.Expense.Id,
                context.Supplier.Id,
                context.Account.Id,
                new DateOnly(2026, 7, 30),
                $"Payment {amount}",
                amount));

        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<SupplierPaymentResponse>();
    }

    private static async Task<ExpenseResponse> CreatePostedExpenseAsync(
        HttpClient client,
        Guid supplierId,
        decimal amount)
    {
        using var create = await client.PostJsonAsync(
            "/api/expenses",
            new ExpenseWriteRequest(
                supplierId,
                null,
                new DateOnly(2026, 7, 30),
                "Payable materials",
                amount));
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
                $"CASH-{Guid.NewGuid():N}"[..12],
                "Petty cash",
                FinancialAccountType.Cash));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<FinancialAccountResponse>();
    }

    private static async Task<PartyResponse> CreateSupplierAsync(HttpClient client)
    {
        using var response = await client.PostJsonAsync(
            "/api/parties",
            new PartyWriteRequest(
                "Anadolu Yapı Malzemeleri",
                PartyKind.Organization,
                [PartyRole.Supplier]));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<PartyResponse>();
    }
}
