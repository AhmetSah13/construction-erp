using System.Net;
using ConstructionERP.Application.Finance;
using ConstructionERP.Application.Parties;
using ConstructionERP.Application.Projects;
using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Parties;
using ConstructionERP.Domain.Projects;
using ConstructionERP.IntegrationTests.Infrastructure;

namespace ConstructionERP.IntegrationTests;

[Collection(ApiCollectionDefinition.Name)]
public sealed class FinanceSummaryEndpointTests(PostgresDatabaseFixture database) : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await database.ResetApplicationDataAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData("GET", "/api/parties/0198f2d0-0000-7000-8000-000000000000/statement")]
    [InlineData("GET", "/api/projects/0198f2d0-0000-7000-8000-000000000000/cost-summary")]
    [InlineData("GET", "/api/financial-accounts/0198f2d0-0000-7000-8000-000000000000/summary")]
    [InlineData("GET", "/api/financial-accounts/0198f2d0-0000-7000-8000-000000000000/movements")]
    public async Task SummaryEndpoints_RejectUnauthenticatedRequests(string method, string path)
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("GET", method);
    }

    [Fact]
    public async Task SupplierStatement_TracksExpensePaymentAndReversals()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var context = await CreateSettledContextAsync(client, expenseAmount: 100_000m, paymentAmount: 40_000m);

        var afterPayment = await GetStatementAsync(client, context.Supplier.Id);
        Assert.Equal(100_000m, afterPayment.TotalDebit);
        Assert.Equal(40_000m, afterPayment.TotalCredit);
        Assert.Equal(60_000m, afterPayment.ClosingBalance);
        Assert.Equal(2, afterPayment.Rows.TotalCount);

        using var reversePayment = await client.PostEmptyAsync($"/api/payments/{context.Payment.Id}/reverse");
        reversePayment.EnsureSuccessStatusCode();

        var afterPaymentReverse = await GetStatementAsync(client, context.Supplier.Id);
        Assert.Equal(100_000m, afterPaymentReverse.ClosingBalance);

        using var reverseExpense = await client.PostEmptyAsync($"/api/expenses/{context.Expense.Id}/reverse");
        reverseExpense.EnsureSuccessStatusCode();

        var afterExpenseReverse = await GetStatementAsync(client, context.Supplier.Id);
        Assert.Equal(0m, afterExpenseReverse.ClosingBalance);
        Assert.Equal(0m, afterExpenseReverse.OpeningBalance);
    }

    [Fact]
    public async Task ProjectCost_IgnoresPayments_AndClearsOnExpenseReversal()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var context = await CreateSettledContextAsync(
            client,
            expenseAmount: 100_000m,
            paymentAmount: 40_000m,
            withProject: true);

        var afterPayment = await GetCostSummaryAsync(client, context.Project!.Id);
        Assert.Equal(100_000m, afterPayment.PostedExpenseAmount);
        Assert.Equal(0m, afterPayment.ReversedExpenseAmount);
        Assert.Equal(100_000m, afterPayment.NetProjectCost);
        Assert.Equal(40_000m, afterPayment.SupplierPaymentAmount);
        Assert.Equal(1, afterPayment.PostedExpenseCount);

        using var reversePayment = await client.PostEmptyAsync($"/api/payments/{context.Payment.Id}/reverse");
        reversePayment.EnsureSuccessStatusCode();
        using var reverseExpense = await client.PostEmptyAsync($"/api/expenses/{context.Expense.Id}/reverse");
        reverseExpense.EnsureSuccessStatusCode();

        var afterReversal = await GetCostSummaryAsync(client, context.Project.Id);
        Assert.Equal(100_000m, afterReversal.PostedExpenseAmount);
        Assert.Equal(100_000m, afterReversal.ReversedExpenseAmount);
        Assert.Equal(0m, afterReversal.NetProjectCost);
        Assert.Equal(0m, afterReversal.SupplierPaymentAmount);
    }

    [Fact]
    public async Task FinancialAccount_SummaryAndMovements_ReflectPaymentAndReversal()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var context = await CreateSettledContextAsync(client, expenseAmount: 100_000m, paymentAmount: 40_000m);

        var summary = await GetAccountSummaryAsync(client, context.Account.Id);
        Assert.Equal(40_000m, summary.TotalOutflow);
        Assert.Equal(0m, summary.TotalReversedOutflow);
        Assert.Equal(-40_000m, summary.NetMovementAmount);

        var movements = await GetAccountMovementsAsync(client, context.Account.Id);
        Assert.Equal(1, movements.Rows.TotalCount);
        Assert.Equal(40_000m, Assert.Single(movements.Rows.Items).Outflow);

        using var reversePayment = await client.PostEmptyAsync($"/api/payments/{context.Payment.Id}/reverse");
        reversePayment.EnsureSuccessStatusCode();

        var after = await GetAccountSummaryAsync(client, context.Account.Id);
        Assert.Equal(40_000m, after.TotalOutflow);
        Assert.Equal(40_000m, after.TotalReversedOutflow);
        Assert.Equal(0m, after.NetMovementAmount);

        var reversedMovements = await GetAccountMovementsAsync(client, context.Account.Id);
        Assert.Equal(2, reversedMovements.Rows.TotalCount);
    }

    [Fact]
    public async Task Statement_SupportsDateProjectAndPaginationFilters()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var supplier = await CreateSupplierAsync(client);
        var projectA = await CreateProjectAsync(client, "PRJ-A");
        var projectB = await CreateProjectAsync(client, "PRJ-B");
        var account = await CreateAccountAsync(client);

        var early = await CreatePostedExpenseAsync(client, supplier.Id, projectA.Id, 10_000m, new DateOnly(2026, 6, 1));
        var mid = await CreatePostedExpenseAsync(client, supplier.Id, projectA.Id, 20_000m, new DateOnly(2026, 7, 15));
        var otherProject = await CreatePostedExpenseAsync(
            client,
            supplier.Id,
            projectB.Id,
            30_000m,
            new DateOnly(2026, 7, 20));

        _ = early;
        _ = mid;
        _ = otherProject;

        var byProject = await GetStatementAsync(
            client,
            supplier.Id,
            $"?projectId={projectA.Id}");
        Assert.Equal(30_000m, byProject.ClosingBalance);
        Assert.Equal(2, byProject.Rows.TotalCount);

        var byDate = await GetStatementAsync(
            client,
            supplier.Id,
            "?fromDate=2026-07-01&toDate=2026-07-31");
        Assert.Equal(10_000m, byDate.OpeningBalance);
        Assert.Equal(60_000m, byDate.ClosingBalance);
        Assert.Equal(2, byDate.Rows.TotalCount);

        var page = await GetStatementAsync(client, supplier.Id, "?page=1&pageSize=1");
        Assert.Single(page.Rows.Items);
        Assert.Equal(3, page.Rows.TotalCount);
        Assert.Equal(3, page.Rows.TotalPages);
        Assert.Equal(10_000m, page.Rows.Items[0].RunningBalance);

        var page2 = await GetStatementAsync(client, supplier.Id, "?page=2&pageSize=1");
        Assert.Single(page2.Rows.Items);
        Assert.Equal(30_000m, page2.Rows.Items[0].RunningBalance);

        using var unusedAccount = await client.GetAsync(
            $"/api/financial-accounts/{account.Id}/summary",
            TestContext.Current.CancellationToken);
        unusedAccount.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task ArchivedPartyAndProject_RemainReportable()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var context = await CreateSettledContextAsync(
            client,
            expenseAmount: 100_000m,
            paymentAmount: 40_000m,
            withProject: true);

        using var archiveParty = await client.PostEmptyAsync($"/api/parties/{context.Supplier.Id}/archive");
        archiveParty.EnsureSuccessStatusCode();
        using var archiveProject = await client.PostEmptyAsync($"/api/projects/{context.Project!.Id}/archive");
        archiveProject.EnsureSuccessStatusCode();

        var statement = await GetStatementAsync(client, context.Supplier.Id);
        Assert.Equal(60_000m, statement.ClosingBalance);

        var cost = await GetCostSummaryAsync(client, context.Project.Id);
        Assert.Equal(100_000m, cost.NetProjectCost);
    }

    [Fact]
    public async Task ProjectCost_MonthlyBreakdown_IsReturnedWhenRequested()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var supplier = await CreateSupplierAsync(client);
        var project = await CreateProjectAsync(client);
        await CreatePostedExpenseAsync(client, supplier.Id, project.Id, 15_000m, new DateOnly(2026, 7, 10));

        using var response = await client.GetAsync(
            $"/api/projects/{project.Id}/cost-summary?includeMonthlyBreakdown=true",
            TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        var summary = await response.ReadAsync<ProjectCostSummaryResponse>();
        var month = Assert.Single(summary.MonthlyBreakdown);
        Assert.Equal(2026, month.Year);
        Assert.Equal(7, month.Month);
        Assert.Equal(15_000m, month.NetProjectCost);
    }

    private sealed record SettledContext(
        PartyResponse Supplier,
        ProjectResponse? Project,
        ExpenseResponse Expense,
        FinancialAccountResponse Account,
        SupplierPaymentResponse Payment);

    private static async Task<SettledContext> CreateSettledContextAsync(
        HttpClient client,
        decimal expenseAmount,
        decimal paymentAmount,
        bool withProject = false)
    {
        var supplier = await CreateSupplierAsync(client);
        ProjectResponse? project = withProject ? await CreateProjectAsync(client) : null;
        var account = await CreateAccountAsync(client);
        var expense = await CreatePostedExpenseAsync(
            client,
            supplier.Id,
            project?.Id,
            expenseAmount,
            new DateOnly(2026, 7, 30));

        using var createPayment = await client.PostJsonAsync(
            "/api/payments",
            new SupplierPaymentWriteRequest(
                expense.Id,
                supplier.Id,
                account.Id,
                new DateOnly(2026, 7, 30),
                "Partial",
                paymentAmount));
        createPayment.EnsureSuccessStatusCode();
        var payment = await createPayment.ReadAsync<SupplierPaymentResponse>();

        using var postPayment = await client.PostEmptyAsync($"/api/payments/{payment.Id}/post");
        postPayment.EnsureSuccessStatusCode();
        payment = await postPayment.ReadAsync<SupplierPaymentResponse>();

        return new SettledContext(supplier, project, expense, account, payment);
    }

    private static async Task<PartyStatementResponse> GetStatementAsync(
        HttpClient client,
        Guid partyId,
        string query = "")
    {
        using var response = await client.GetAsync(
            $"/api/parties/{partyId}/statement{query}",
            TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<PartyStatementResponse>();
    }

    private static async Task<ProjectCostSummaryResponse> GetCostSummaryAsync(
        HttpClient client,
        Guid projectId)
    {
        using var response = await client.GetAsync(
            $"/api/projects/{projectId}/cost-summary",
            TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<ProjectCostSummaryResponse>();
    }

    private static async Task<FinancialAccountSummaryResponse> GetAccountSummaryAsync(
        HttpClient client,
        Guid accountId)
    {
        using var response = await client.GetAsync(
            $"/api/financial-accounts/{accountId}/summary",
            TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<FinancialAccountSummaryResponse>();
    }

    private static async Task<FinancialAccountMovementListResponse> GetAccountMovementsAsync(
        HttpClient client,
        Guid accountId)
    {
        using var response = await client.GetAsync(
            $"/api/financial-accounts/{accountId}/movements",
            TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<FinancialAccountMovementListResponse>();
    }

    private static async Task<ExpenseResponse> CreatePostedExpenseAsync(
        HttpClient client,
        Guid supplierId,
        Guid? projectId,
        decimal amount,
        DateOnly expenseDate)
    {
        using var create = await client.PostJsonAsync(
            "/api/expenses",
            new ExpenseWriteRequest(
                supplierId,
                projectId,
                expenseDate,
                "Materials",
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
                $"Supplier {Guid.NewGuid():N}"[..20],
                PartyKind.Organization,
                [PartyRole.Supplier]));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<PartyResponse>();
    }

    private static async Task<ProjectResponse> CreateProjectAsync(
        HttpClient client,
        string? codePrefix = null)
    {
        var code = codePrefix is null
            ? $"SITE-{Guid.NewGuid():N}"[..12]
            : $"{codePrefix}-{Guid.NewGuid():N}"[..12];

        using var response = await client.PostJsonAsync(
            "/api/projects",
            new ProjectWriteRequest(code, "Riverside", ProjectStatus.Active));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<ProjectResponse>();
    }
}
