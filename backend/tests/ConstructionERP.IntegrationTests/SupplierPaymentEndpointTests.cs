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

[Collection(ApiCollectionDefinition.Name)]
public sealed class SupplierPaymentEndpointTests(PostgresDatabaseFixture database) : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await database.ResetApplicationDataAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData("GET", "/api/payments")]
    [InlineData("GET", "/api/financial-accounts")]
    [InlineData("POST", "/api/payments")]
    [InlineData("POST", "/api/financial-accounts")]
    [InlineData("PUT", "/api/payments/0198f2d0-0000-7000-8000-000000000000")]
    [InlineData("PUT", "/api/financial-accounts/0198f2d0-0000-7000-8000-000000000000")]
    [InlineData("POST", "/api/payments/0198f2d0-0000-7000-8000-000000000000/post")]
    [InlineData("POST", "/api/payments/0198f2d0-0000-7000-8000-000000000000/reverse")]
    [InlineData("POST", "/api/financial-accounts/0198f2d0-0000-7000-8000-000000000000/archive")]
    [InlineData("GET", "/api/expenses/0198f2d0-0000-7000-8000-000000000000/settlement-summary")]
    public async Task EveryEndpoint_RejectsUnauthenticatedRequests(string method, string path)
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        var paymentBody = new SupplierPaymentWriteRequest(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            new DateOnly(2026, 7, 30),
            "Unauth",
            1_000m);

        var accountBody = new FinancialAccountWriteRequest(
            "CASH-X",
            "Cash",
            FinancialAccountType.Cash);

        using var response = method switch
        {
            "GET" => await client.GetAsync(path, TestContext.Current.CancellationToken),
            "PUT" when path.Contains("payments", StringComparison.Ordinal) =>
                await client.PutJsonAsync(path, paymentBody),
            "PUT" => await client.PutJsonAsync(path, accountBody),
            "POST" when path.EndsWith("/post", StringComparison.Ordinal)
                || path.EndsWith("/reverse", StringComparison.Ordinal)
                || path.EndsWith("/archive", StringComparison.Ordinal)
                => await client.PostEmptyAsync(path),
            "POST" when path.Contains("payments", StringComparison.Ordinal) =>
                await client.PostJsonAsync(path, paymentBody),
            _ => await client.PostJsonAsync(path, accountBody),
        };

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task HardDelete_IsNotExposed_ForAccountsOrPayments()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var account = await CreateAccountAsync(client);
        var payment = await CreateDraftPaymentAsync(client, amount: 10_000m);

        foreach (var path in new[]
                 {
                     $"/api/financial-accounts/{account.Id}",
                     $"/api/payments/{payment.Id}",
                 })
        {
            using var request = new HttpRequestMessage(HttpMethod.Delete, path);
            request.Headers.Add("X-CSRF-TOKEN", await client.GetAntiforgeryTokenAsync());
            using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
        }
    }

    [Fact]
    public async Task PartialPayments_SucceedUntilTheExpenseIsFullySettled()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var context = await CreatePayableContextAsync(client, expenseAmount: 100_000m);

        var first = await CreateDraftPaymentAsync(client, context, 40_000m);
        using var postFirst = await client.PostEmptyAsync($"/api/payments/{first.Id}/post");
        Assert.Equal(HttpStatusCode.OK, postFirst.StatusCode);

        var second = await CreateDraftPaymentAsync(client, context, 60_000m);
        using var postSecond = await client.PostEmptyAsync($"/api/payments/{second.Id}/post");
        Assert.Equal(HttpStatusCode.OK, postSecond.StatusCode);

        using var summaryResponse = await client.GetAsync(
            $"/api/expenses/{context.Expense.Id}/settlement-summary",
            TestContext.Current.CancellationToken);
        summaryResponse.EnsureSuccessStatusCode();

        var summary = await summaryResponse.ReadAsync<ExpenseSettlementSummary>();

        Assert.Equal(100_000m, summary.ExpenseAmount);
        Assert.Equal(100_000m, summary.PostedPaymentAmount);
        Assert.Equal(0m, summary.RemainingAmount);
        Assert.True(summary.IsFullySettled);

        using var overpay = await client.PostJsonAsync(
            "/api/payments",
            new SupplierPaymentWriteRequest(
                context.Expense.Id,
                context.Supplier.Id,
                context.Account.Id,
                new DateOnly(2026, 7, 30),
                "Overpay",
                1m));

        Assert.Equal(HttpStatusCode.Conflict, overpay.StatusCode);
    }

    [Fact]
    public async Task Overpayment_IsRejectedOnCreate()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var context = await CreatePayableContextAsync(client, expenseAmount: 50_000m);

        using var response = await client.PostJsonAsync(
            "/api/payments",
            new SupplierPaymentWriteRequest(
                context.Expense.Id,
                context.Supplier.Id,
                context.Account.Id,
                new DateOnly(2026, 7, 30),
                "Too much",
                50_000.01m));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Payment_RejectsMismatchedSupplierAndArchivedAccount()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var context = await CreatePayableContextAsync(client);
        var otherSupplier = await CreateSupplierAsync(client, "Other Supplier");

        using var mismatch = await client.PostJsonAsync(
            "/api/payments",
            new SupplierPaymentWriteRequest(
                context.Expense.Id,
                otherSupplier.Id,
                context.Account.Id,
                new DateOnly(2026, 7, 30),
                "Wrong supplier",
                1_000m));

        Assert.Equal(HttpStatusCode.BadRequest, mismatch.StatusCode);

        using var archive = await client.PostEmptyAsync(
            $"/api/financial-accounts/{context.Account.Id}/archive");
        archive.EnsureSuccessStatusCode();

        using var archivedAccount = await client.PostJsonAsync(
            "/api/payments",
            new SupplierPaymentWriteRequest(
                context.Expense.Id,
                context.Supplier.Id,
                context.Account.Id,
                new DateOnly(2026, 7, 30),
                "Archived account",
                1_000m));

        Assert.Equal(HttpStatusCode.BadRequest, archivedAccount.StatusCode);
    }

    [Fact]
    public async Task Post_CreatesExactlyOneSettlementMovement_AndPostingTwiceDoesNotDuplicate()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var payment = await CreateDraftPaymentAsync(client, amount: 25_000m);

        using var first = await client.PostEmptyAsync($"/api/payments/{payment.Id}/post");
        using var second = await client.PostEmptyAsync($"/api/payments/{payment.Id}/post");

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();

        var movements = await db.FinancialMovements
            .AsNoTracking()
            .Where(movement => movement.PaymentId == payment.Id)
            .ToListAsync(TestContext.Current.CancellationToken);

        var movement = Assert.Single(movements);
        Assert.Equal(FinancialMovementKind.SupplierPaymentSettlement, movement.Kind);
        Assert.Equal(-25_000m, movement.SignedAmount);
    }

    [Fact]
    public async Task Reverse_CreatesOppositeMovement_AndRestoresOutstandingAmount()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var context = await CreatePayableContextAsync(client, expenseAmount: 100_000m);
        var payment = await CreateDraftPaymentAsync(client, context, 40_000m);

        using var post = await client.PostEmptyAsync($"/api/payments/{payment.Id}/post");
        post.EnsureSuccessStatusCode();

        using var reverse = await client.PostEmptyAsync($"/api/payments/{payment.Id}/reverse");
        Assert.Equal(HttpStatusCode.OK, reverse.StatusCode);

        using var secondReverse = await client.PostEmptyAsync($"/api/payments/{payment.Id}/reverse");
        Assert.Equal(HttpStatusCode.Conflict, secondReverse.StatusCode);

        using var summaryResponse = await client.GetAsync(
            $"/api/expenses/{context.Expense.Id}/settlement-summary",
            TestContext.Current.CancellationToken);
        var summary = await summaryResponse.ReadAsync<ExpenseSettlementSummary>();

        Assert.Equal(0m, summary.PostedPaymentAmount);
        Assert.Equal(100_000m, summary.RemainingAmount);
        Assert.False(summary.IsFullySettled);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();

        var opposite = await db.FinancialMovements
            .AsNoTracking()
            .SingleAsync(
                movement => movement.Kind == FinancialMovementKind.SupplierPaymentSettlementReversal
                            && movement.ExpenseId == context.Expense.Id,
                TestContext.Current.CancellationToken);

        Assert.Equal(40_000m, opposite.SignedAmount);
    }

    [Fact]
    public async Task PostedPayment_CannotBeUpdated()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var payment = await CreateDraftPaymentAsync(client, amount: 10_000m);
        using var post = await client.PostEmptyAsync($"/api/payments/{payment.Id}/post");
        post.EnsureSuccessStatusCode();

        using var update = await client.PutJsonAsync(
            $"/api/payments/{payment.Id}",
            new SupplierPaymentWriteRequest(
                payment.ExpenseId,
                payment.SupplierPartyId,
                payment.FinancialAccountId,
                payment.PaymentDate,
                "Tamper",
                5_000m));

        Assert.Equal(HttpStatusCode.Conflict, update.StatusCode);
    }

    [Fact]
    public async Task ConcurrentPosts_CannotOverpayTheExpense()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var context = await CreatePayableContextAsync(client, expenseAmount: 100_000m);

        var draftA = await CreateDraftPaymentAsync(client, context, 60_000m);
        var draftB = await CreateDraftPaymentAsync(client, context, 60_000m);

        using var clientA = await factory.CreateAdministratorClientAsync();
        using var clientB = await factory.CreateAdministratorClientAsync();

        var results = await Task.WhenAll(
            clientA.PostEmptyAsync($"/api/payments/{draftA.Id}/post"),
            clientB.PostEmptyAsync($"/api/payments/{draftB.Id}/post"));

        using var responseA = results[0];
        using var responseB = results[1];

        var statuses = new[] { responseA.StatusCode, responseB.StatusCode };
        Assert.Contains(HttpStatusCode.OK, statuses);
        Assert.Contains(HttpStatusCode.Conflict, statuses);

        using var summaryResponse = await client.GetAsync(
            $"/api/expenses/{context.Expense.Id}/settlement-summary",
            TestContext.Current.CancellationToken);
        var summary = await summaryResponse.ReadAsync<ExpenseSettlementSummary>();

        Assert.Equal(60_000m, summary.PostedPaymentAmount);
        Assert.Equal(40_000m, summary.RemainingAmount);
        Assert.True(summary.PostedPaymentAmount <= summary.ExpenseAmount);
    }

    [Fact]
    public async Task Accounts_CanBeCreatedUpdatedAndArchived()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        using var create = await client.PostJsonAsync(
            "/api/financial-accounts",
            new FinancialAccountWriteRequest("BANK-1", "Ziraat", FinancialAccountType.Bank));

        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var created = await create.ReadAsync<FinancialAccountResponse>();

        using var update = await client.PutJsonAsync(
            $"/api/financial-accounts/{created.Id}",
            new FinancialAccountWriteRequest("BANK-1", "Ziraat Main", FinancialAccountType.Bank));
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        using var archive = await client.PostEmptyAsync(
            $"/api/financial-accounts/{created.Id}/archive");
        Assert.Equal(HttpStatusCode.OK, archive.StatusCode);
        Assert.True((await archive.ReadAsync<FinancialAccountResponse>()).IsArchived);
    }

    private sealed record PayableContext(
        PartyResponse Supplier,
        ExpenseResponse Expense,
        FinancialAccountResponse Account);

    private static async Task<PayableContext> CreatePayableContextAsync(
        HttpClient client,
        decimal expenseAmount = 100_000m)
    {
        var supplier = await CreateSupplierAsync(client);
        var account = await CreateAccountAsync(client);
        var expense = await CreatePostedExpenseAsync(client, supplier.Id, expenseAmount);
        return new PayableContext(supplier, expense, account);
    }

    private static async Task<SupplierPaymentResponse> CreateDraftPaymentAsync(
        HttpClient client,
        decimal amount) =>
        await CreateDraftPaymentAsync(client, await CreatePayableContextAsync(client), amount);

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

    private static async Task<PartyResponse> CreateSupplierAsync(
        HttpClient client,
        string displayName = "Anadolu Yapı Malzemeleri")
    {
        using var response = await client.PostJsonAsync(
            "/api/parties",
            new PartyWriteRequest(
                displayName,
                PartyKind.Organization,
                [PartyRole.Supplier]));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<PartyResponse>();
    }
}
