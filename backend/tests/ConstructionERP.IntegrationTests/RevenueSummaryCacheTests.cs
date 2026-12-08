using System.Net;
using ConstructionERP.Application.Finance;
using ConstructionERP.Application.Parties;
using ConstructionERP.Application.Projects;
using ConstructionERP.Domain.Parties;
using ConstructionERP.Domain.Projects;
using ConstructionERP.Infrastructure.Caching;
using ConstructionERP.IntegrationTests.Infrastructure;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Testcontainers.Redis;

namespace ConstructionERP.IntegrationTests;

/// <summary>
/// Redis cache-aside behaviour of the project revenue summary, against a real Redis and the
/// real PostgreSQL container. PostgreSQL stays the source of truth in every case.
/// </summary>
[Collection(ApiCollectionDefinition.Name)]
public sealed class RevenueSummaryCacheTests(PostgresDatabaseFixture database) : IAsyncLifetime
{
    private readonly RedisContainer _redis = new RedisBuilder("redis:7-alpine").Build();

    public async ValueTask InitializeAsync()
    {
        await database.ResetApplicationDataAsync();
        await _redis.StartAsync();
    }

    public async ValueTask DisposeAsync() => await _redis.DisposeAsync();

    [Fact]
    public async Task RevenueSummary_IsCachedOnRead_AndEvictedAfterReceivableIsPosted()
    {
        using var factory = new ApiFactory(
            database.ConnectionString, configureServices: UseRedis(_redis.GetConnectionString()));
        using var client = await factory.CreateAdministratorClientAsync();
        var (customerId, projectId) = await CreateCustomerAndProjectAsync(client);
        await CreateAndPostReceivableAsync(client, customerId, projectId, 1_000m);
        var cache = factory.Services.GetRequiredService<IDistributedCache>();
        var key = ProjectRevenueSummaryCache.KeyFor(projectId);

        // The posting above already evicted; nothing is cached until the first read.
        Assert.Null(await cache.GetAsync(key, TestContext.Current.CancellationToken));

        var first = await GetSummaryAsync(client, projectId);
        Assert.Equal(1_000m, first.NetReceivableAmount);
        Assert.NotNull(await cache.GetAsync(key, TestContext.Current.CancellationToken));

        // A second receivable commits a new FinancialMovement: the entry must be evicted so the
        // next read reflects the database, not the stale copy.
        await CreateAndPostReceivableAsync(client, customerId, projectId, 250m);
        Assert.Null(await cache.GetAsync(key, TestContext.Current.CancellationToken));

        var second = await GetSummaryAsync(client, projectId);
        Assert.Equal(1_250m, second.NetReceivableAmount);
        Assert.NotNull(await cache.GetAsync(key, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RevenueSummary_AndWrites_StillWork_WhenRedisIsUnavailable()
    {
        // Nothing listens on this port: every cache command fails.
        using var factory = new ApiFactory(
            database.ConnectionString, configureServices: UseRedis("localhost:1"));
        using var client = await factory.CreateAdministratorClientAsync();
        var (customerId, projectId) = await CreateCustomerAndProjectAsync(client);

        // The posting must commit even though invalidation cannot reach Redis.
        await CreateAndPostReceivableAsync(client, customerId, projectId, 500m);

        var summary = await GetSummaryAsync(client, projectId);
        Assert.Equal(500m, summary.NetReceivableAmount);
    }

    [Fact]
    public async Task RevenueSummary_RejectsUnauthenticatedRequests_EvenWhenCached()
    {
        using var factory = new ApiFactory(
            database.ConnectionString, configureServices: UseRedis(_redis.GetConnectionString()));
        using var admin = await factory.CreateAdministratorClientAsync();
        var (_, projectId) = await CreateCustomerAndProjectAsync(admin);
        await GetSummaryAsync(admin, projectId);

        using var anonymous = factory.CreateClient();
        using var response = await anonymous.GetAsync(
            $"/api/projects/{projectId}/revenue-summary", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static Action<IServiceCollection> UseRedis(string connectionString) => services =>
    {
        services.RemoveAll<IDistributedCache>();
        services.AddStackExchangeRedisCache(options =>
        {
            var redis = StackExchange.Redis.ConfigurationOptions.Parse(connectionString);
            redis.AbortOnConnectFail = false;
            redis.ConnectTimeout = 300;
            redis.AsyncTimeout = 300;
            redis.SyncTimeout = 300;
            options.ConfigurationOptions = redis;
        });
    };

    private static async Task<(Guid CustomerId, Guid ProjectId)> CreateCustomerAndProjectAsync(HttpClient client)
    {
        using var partyResponse = await client.PostJsonAsync("/api/parties", new PartyWriteRequest(
            $"Cache customer {Guid.NewGuid():N}"[..24], PartyKind.Organization, [PartyRole.Customer]));
        partyResponse.EnsureSuccessStatusCode();
        var customer = await partyResponse.ReadAsync<PartyResponse>();

        using var projectResponse = await client.PostJsonAsync("/api/projects", new ProjectWriteRequest(
            $"CCH-{Guid.NewGuid():N}"[..12], "Cache project", ProjectStatus.Active, customer.Id));
        projectResponse.EnsureSuccessStatusCode();
        var project = await projectResponse.ReadAsync<ProjectResponse>();
        return (customer.Id, project.Id);
    }

    private static async Task CreateAndPostReceivableAsync(
        HttpClient client, Guid customerId, Guid projectId, decimal amount)
    {
        using var create = await client.PostJsonAsync("/api/customer-receivables",
            new CustomerReceivableWriteRequest(customerId, projectId, new DateOnly(2026, 7, 30),
                new DateOnly(2026, 8, 30), "Progress billing", amount));
        create.EnsureSuccessStatusCode();
        var item = await create.ReadAsync<CustomerReceivableResponse>();
        using var post = await client.PostEmptyAsync($"/api/customer-receivables/{item.Id}/post");
        post.EnsureSuccessStatusCode();
    }

    private static async Task<ProjectRevenueSummaryResponse> GetSummaryAsync(HttpClient client, Guid projectId)
    {
        using var response = await client.GetAsync(
            $"/api/projects/{projectId}/revenue-summary", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<ProjectRevenueSummaryResponse>();
    }
}
