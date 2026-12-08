using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Threading.Channels;
using ConstructionERP.Api.Notifications;
using ConstructionERP.Application.Common;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Application.Parties;
using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Inventory;
using ConstructionERP.Domain.Parties;
using ConstructionERP.Infrastructure.Persistence;
using ConstructionERP.IntegrationTests.Infrastructure;
using MassTransit;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.RabbitMq;

namespace ConstructionERP.IntegrationTests;

/// <summary>
/// Goods receipt posted -> MassTransit -> RabbitMQ -> consumer -> SignalR, against a real
/// RabbitMQ and PostgreSQL, plus the hub's authorization and failure isolation.
/// </summary>
[Collection(ApiCollectionDefinition.Name)]
public sealed class NotificationTests(PostgresDatabaseFixture database) : IAsyncLifetime
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(20);

    private readonly RabbitMqContainer _rabbit = new RabbitMqBuilder("rabbitmq:4-alpine")
        .WithUsername("erp_test")
        .WithPassword("erp_test_pw")
        .Build();

    public async ValueTask InitializeAsync()
    {
        await database.ResetApplicationDataAsync();
        await _rabbit.StartAsync();
    }

    public async ValueTask DisposeAsync() => await _rabbit.DisposeAsync();

    [Fact]
    public async Task PostedGoodsReceipt_ReachesConnectedAuthorizedUser_WithMinimalPayload()
    {
        using var factory = RabbitFactory();
        var cookies = new CookieContainer();
        using var client = factory.CreateDefaultClient(new CookieContainerHandler(cookies));
        (await client.SignInAsync(
            PostgresDatabaseFixture.AdministratorEmail, PostgresDatabaseFixture.AdministratorPassword))
            .EnsureSuccessStatusCode();
        var (hub, received) = await ConnectAsync(factory, cookies);
        await using var hubScope = hub;

        var receipt = await CreateDraftReceiptAsync(client);
        using var post = await client.PostEmptyAsync($"/api/inventory/goods-receipts/{receipt.Id}/post");
        post.EnsureSuccessStatusCode();

        var notification = await received.Reader.ReadAsync(new CancellationTokenSource(Wait).Token);
        Assert.Equal(receipt.Id, notification.GoodsReceiptId);
        Assert.Equal(receipt.ReceiptNumber, notification.ReceiptNumber);

        // The payload type has no supplier, product, quantity or amount to leak.
        Assert.Equal(
            ["GoodsReceiptId", "ReceiptNumber", "PostedAtUtc"],
            typeof(GoodsReceiptPostedNotification).GetProperties().Select(p => p.Name));
    }

    [Fact]
    public async Task RedeliveredEvent_IsNotifiedOnlyOnce()
    {
        using var factory = RabbitFactory();
        var cookies = new CookieContainer();
        using var client = factory.CreateDefaultClient(new CookieContainerHandler(cookies));
        (await client.SignInAsync(
            PostgresDatabaseFixture.AdministratorEmail, PostgresDatabaseFixture.AdministratorPassword))
            .EnsureSuccessStatusCode();
        var (hub, received) = await ConnectAsync(factory, cookies);
        await using var hubScope = hub;

        // Publishing before the consumer's queue is bound would drop the message.
        await factory.Services.GetRequiredService<IBusControl>()
            .WaitForHealthStatus(BusHealthStatus.Healthy, Wait);

        var message = new GoodsReceiptPosted(Guid.NewGuid(), Guid.NewGuid(), "GR-DUP", DateTime.UtcNow);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var bus = scope.ServiceProvider.GetRequiredService<IPublishEndpoint>();
            await bus.Publish(message, TestContext.Current.CancellationToken);
            await bus.Publish(message, TestContext.Current.CancellationToken);
        }

        await received.Reader.ReadAsync(new CancellationTokenSource(Wait).Token);
        await Task.Delay(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
        Assert.False(received.Reader.TryRead(out _), "the duplicate must be skipped");
    }

    [Fact]
    public async Task Posting_StillCommits_WhenBrokerIsUnavailable()
    {
        // Nothing listens on this port: publishing fails, the posting must not.
        using var factory = new ApiFactory(database.ConnectionString, settings: new Dictionary<string, string?>
        {
            ["Messaging:Enabled"] = "true",
            ["Messaging:Host"] = "localhost",
            ["Messaging:Port"] = "1",
            ["Messaging:Username"] = "x",
            ["Messaging:Password"] = "x",
            ["Messaging:PublishTimeoutSeconds"] = "1",
        });
        using var client = await factory.CreateAdministratorClientAsync();
        var receipt = await CreateDraftReceiptAsync(client);

        using var post = await client.PostEmptyAsync($"/api/inventory/goods-receipts/{receipt.Id}/post");

        post.EnsureSuccessStatusCode();
        var posted = await post.ReadAsync<GoodsReceiptResponse>();
        Assert.Equal(PurchasingDocumentStatus.Posted, posted.Status);
    }

    [Fact]
    public async Task Hub_RejectsAnonymousAndUnauthorizedUsers()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        var negotiate = $"{NotificationHub.Path}/negotiate?negotiateVersion=1";

        using var anonymous = factory.CreateClient();
        using var anonymousResponse = await anonymous.PostAsync(
            negotiate, content: null, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);

        using var noRole = await factory.CreateUnprivilegedClientAsync();
        using var noRoleResponse = await noRole.PostAsync(
            negotiate, content: null, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, noRoleResponse.StatusCode);
    }

    private ApiFactory RabbitFactory() => new(database.ConnectionString, settings: new Dictionary<string, string?>
    {
        ["Messaging:Enabled"] = "true",
        ["Messaging:Host"] = _rabbit.Hostname,
        ["Messaging:Port"] = _rabbit.GetMappedPublicPort(5672).ToString(System.Globalization.CultureInfo.InvariantCulture),
        ["Messaging:Username"] = "erp_test",
        ["Messaging:Password"] = "erp_test_pw",
    });

    /// <summary>Opens the hub over WebSockets with the signed-in user's cookies, like the browser.</summary>
    private static async Task<(HubConnection Hub, Channel<GoodsReceiptPostedNotification> Received)> ConnectAsync(
        ApiFactory factory, CookieContainer cookies)
    {
        var channel = Channel.CreateUnbounded<GoodsReceiptPostedNotification>();
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, NotificationHub.Path), options =>
            {
                options.Transports = HttpTransportType.WebSockets;
                options.SkipNegotiation = true;
                options.WebSocketFactory = async (context, cancellationToken) =>
                {
                    var socket = factory.Server.CreateWebSocketClient();
                    socket.ConfigureRequest = request =>
                        request.Headers["Cookie"] = cookies.GetCookieHeader(factory.Server.BaseAddress);
                    return await socket.ConnectAsync(context.Uri, cancellationToken);
                };
            })
            .Build();
        connection.On<GoodsReceiptPostedNotification>(
            NotificationHub.GoodsReceiptPostedMethod, notification => channel.Writer.TryWrite(notification));
        await connection.StartAsync(TestContext.Current.CancellationToken);
        return (connection, channel);
    }

    private async Task<GoodsReceiptResponse> CreateDraftReceiptAsync(HttpClient client)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTime(2026, 8, 2, 12, 0, 0, DateTimeKind.Utc);
        var options = new DbContextOptionsBuilder<ConstructionErpDbContext>()
            .UseNpgsql(database.ConnectionString).Options;
        await using var db = new ConstructionErpDbContext(options);
        var unit = UnitOfMeasure.Create(new UnitOfMeasureDetails($"U-{suffix}", $"Unit {suffix}", 3), now);
        var product = Product.Create(new ProductDetails($"P-{suffix}", $"Product {suffix}", unit.Id), now);
        var warehouse = Warehouse.Create(new WarehouseDetails($"W-{suffix}", $"Warehouse {suffix}"), now);
        db.AddRange(unit, product, warehouse);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        using var supplierResponse = await client.PostJsonAsync("/api/parties", new PartyWriteRequest(
            $"Supplier {suffix}", PartyKind.Organization, [PartyRole.Supplier]));
        supplierResponse.EnsureSuccessStatusCode();
        var supplier = await supplierResponse.ReadAsync<PartyResponse>();

        using var create = await client.PostJsonAsync("/api/inventory/goods-receipts",
            new GoodsReceiptWriteRequest(supplier.Id, warehouse.Id, new DateOnly(2026, 8, 1),
                Currencies.Try, null, null, null, null, [new(product.Id, 2m, 10m)]));
        create.EnsureSuccessStatusCode();
        return await create.ReadAsync<GoodsReceiptResponse>();
    }
}
