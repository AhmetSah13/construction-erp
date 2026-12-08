using System.Net;
using ConstructionERP.Api.BackgroundJobs;
using ConstructionERP.Application.Finance;
using ConstructionERP.Application.Parties;
using ConstructionERP.Domain.Parties;
using ConstructionERP.Infrastructure.Persistence;
using ConstructionERP.IntegrationTests.Infrastructure;
using ConstructionERP.Domain.Finance;
using Hangfire;
using Hangfire.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ConstructionERP.IntegrationTests;

/// <summary>Hangfire wiring and the overdue receivables summary job, on real PostgreSQL.</summary>
[Collection(ApiCollectionDefinition.Name)]
public sealed class BackgroundJobTests(PostgresDatabaseFixture database) : IAsyncLifetime
{
    private static readonly Dictionary<string, string?> HangfireEnabled = new()
    {
        ["BackgroundJobs:Enabled"] = "true",
        ["BackgroundJobs:OverdueReceivablesCron"] = "30 4 * * *",
    };

    public async ValueTask InitializeAsync() => await database.ResetApplicationDataAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Summary_CountsOnlyPostedUnsettledReceivablesPastDue_InAgeingBuckets()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var customerId = await CreateCustomerAsync(client);
        var account = await CreateAccountAsync(client);

        // As of 2026-10-15: due 2026-10-01 (14 d), 2026-08-30 (46 d), 2026-07-01 (106 d).
        await CreateReceivableAsync(client, customerId, new DateOnly(2026, 10, 1), 100m, post: true);
        await CreateReceivableAsync(client, customerId, new DateOnly(2026, 8, 30), 100m, post: true);
        await CreateReceivableAsync(client, customerId, new DateOnly(2026, 7, 1), 100m, post: true);

        // Excluded: not yet due, still a draft, and fully collected.
        await CreateReceivableAsync(client, customerId, new DateOnly(2026, 12, 1), 100m, post: true);
        await CreateReceivableAsync(client, customerId, new DateOnly(2026, 6, 1), 100m, post: false);
        var settled = await CreateReceivableAsync(client, customerId, new DateOnly(2026, 6, 15), 100m, post: true);
        await CollectAsync(client, settled, customerId, account, 100m);

        // Partially collected receivables are still overdue.
        var partial = await CreateReceivableAsync(client, customerId, new DateOnly(2026, 9, 1), 100m, post: true);
        await CollectAsync(client, partial, customerId, account, 40m);

        await using var scope = factory.Services.CreateAsyncScope();
        var job = new OverdueReceivablesSummaryJob(
            scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>(),
            new FixedTimeProvider(new DateTimeOffset(2026, 10, 15, 8, 0, 0, TimeSpan.Zero)),
            NullLogger<OverdueReceivablesSummaryJob>.Instance);

        var summary = await job.SummarizeAsync(TestContext.Current.CancellationToken);

        Assert.Equal(new DateOnly(2026, 10, 15), summary.AsOfDate);
        Assert.Equal(4, summary.OverdueCount);
        Assert.Equal(1, summary.OverdueUpTo30Days);
        Assert.Equal(2, summary.Overdue31To60Days); // 46 d and 44 d (the partially collected one)
        Assert.Equal(1, summary.OverdueOver60Days);
        Assert.Equal(106, summary.MaxDaysOverdue);

        // Running it again is safe: read-only, so the result does not change.
        Assert.Equal(summary, await job.SummarizeAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Job_RegistersRecurringSchedule_FromConfiguration()
    {
        using var factory = new ApiFactory(database.ConnectionString, settings: HangfireEnabled);
        using var client = factory.CreateClient(); // starts the host, which registers the job

        var storage = factory.Services.GetRequiredService<JobStorage>();
        using var connection = storage.GetConnection();
        var recurring = connection.GetRecurringJobs()
            .Single(job => job.Id == OverdueReceivablesSummaryJob.RecurringJobId);

        Assert.Equal("30 4 * * *", recurring.Cron);
    }

    [Fact]
    public async Task Dashboard_IsRestrictedToAuthorizedAdministrators()
    {
        using var factory = new ApiFactory(database.ConnectionString, settings: HangfireEnabled);

        using var anonymous = factory.CreateClient();
        using var anonymousResponse = await anonymous.GetAsync(
            BackgroundJobSetup.DashboardPath, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);

        using var unprivileged = await factory.CreateUnprivilegedClientAsync();
        using var unprivilegedResponse = await unprivileged.GetAsync(
            BackgroundJobSetup.DashboardPath, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, unprivilegedResponse.StatusCode);

        using var administrator = await factory.CreateAdministratorClientAsync();
        using var administratorResponse = await administrator.GetAsync(
            BackgroundJobSetup.DashboardPath, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, administratorResponse.StatusCode);
    }

    [Fact]
    public async Task Dashboard_IsNotMapped_WhenBackgroundJobsAreDisabled()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var administrator = await factory.CreateAdministratorClientAsync();

        using var response = await administrator.GetAsync(
            BackgroundJobSetup.DashboardPath, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static async Task<Guid> CreateCustomerAsync(HttpClient client)
    {
        using var response = await client.PostJsonAsync("/api/parties", new PartyWriteRequest(
            $"Job customer {Guid.NewGuid():N}"[..24], PartyKind.Organization, [PartyRole.Customer]));
        response.EnsureSuccessStatusCode();
        return (await response.ReadAsync<PartyResponse>()).Id;
    }

    private static async Task<Guid> CreateAccountAsync(HttpClient client)
    {
        using var response = await client.PostJsonAsync("/api/financial-accounts",
            new FinancialAccountWriteRequest($"BANK-{Guid.NewGuid():N}"[..12], "Job bank",
                FinancialAccountType.Bank));
        response.EnsureSuccessStatusCode();
        return (await response.ReadAsync<FinancialAccountResponse>()).Id;
    }

    private static async Task<Guid> CreateReceivableAsync(
        HttpClient client, Guid customerId, DateOnly dueDate, decimal amount, bool post)
    {
        using var create = await client.PostJsonAsync("/api/customer-receivables",
            new CustomerReceivableWriteRequest(customerId, null, new DateOnly(2026, 5, 1),
                dueDate, "Job fixture", amount));
        create.EnsureSuccessStatusCode();
        var id = (await create.ReadAsync<CustomerReceivableResponse>()).Id;

        if (post)
        {
            using var posted = await client.PostEmptyAsync($"/api/customer-receivables/{id}/post");
            posted.EnsureSuccessStatusCode();
        }

        return id;
    }

    private static async Task CollectAsync(
        HttpClient client, Guid receivableId, Guid customerId, Guid accountId, decimal amount)
    {
        using var create = await client.PostJsonAsync("/api/customer-collections",
            new CustomerCollectionWriteRequest(receivableId, customerId, accountId,
                new DateOnly(2026, 9, 2), "Job fixture collection", amount));
        create.EnsureSuccessStatusCode();
        var id = (await create.ReadAsync<CustomerCollectionResponse>()).Id;
        using var posted = await client.PostEmptyAsync($"/api/customer-collections/{id}/post");
        posted.EnsureSuccessStatusCode();
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
