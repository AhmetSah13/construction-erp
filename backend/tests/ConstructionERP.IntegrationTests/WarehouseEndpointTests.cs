using System.Net;
using ConstructionERP.Application.Common;
using ConstructionERP.Application.Inventory;
using ConstructionERP.IntegrationTests.Infrastructure;

namespace ConstructionERP.IntegrationTests;

[Collection(ApiCollectionDefinition.Name)]
public sealed class WarehouseEndpointTests(PostgresDatabaseFixture database) : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await database.ResetApplicationDataAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData("GET", "/api/inventory/warehouses")]
    [InlineData("GET", "/api/inventory/warehouses/0198f2d0-0000-7000-8000-000000000000")]
    [InlineData("POST", "/api/inventory/warehouses")]
    [InlineData("PUT", "/api/inventory/warehouses/0198f2d0-0000-7000-8000-000000000000")]
    [InlineData("POST", "/api/inventory/warehouses/0198f2d0-0000-7000-8000-000000000000/archive")]
    public async Task EveryEndpoint_RejectsUnauthenticatedRequests(string method, string path)
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        using var response = method switch
        {
            "GET" => await client.GetAsync(path, TestContext.Current.CancellationToken),
            "PUT" => await client.PutJsonAsync(path, ValidRequest()),
            _ => await client.PostJsonAsync(path, ValidRequest()),
        };

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task HardDelete_IsNotExposed()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var warehouse = await CreateAsync(client, ValidRequest());

        using var request = new HttpRequestMessage(
            HttpMethod.Delete,
            $"/api/inventory/warehouses/{warehouse.Id}");
        request.Headers.Add("X-CSRF-TOKEN", await client.GetAntiforgeryTokenAsync());

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    [Fact]
    public async Task Create_StoresTheWarehouse()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        using var response = await client.PostJsonAsync("/api/inventory/warehouses", ValidRequest());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = await response.ReadAsync<WarehouseResponse>();

        Assert.Equal("WH-1", created.Code);
        Assert.False(created.IsArchived);
        Assert.Equal($"/api/inventory/warehouses/{created.Id}", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Create_RejectsADuplicateCode_IgnoringCase()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        await CreateAsync(client, ValidRequest() with { Code = "WH-1" });

        using var response = await client.PostJsonAsync(
            "/api/inventory/warehouses",
            ValidRequest() with { Code = "wh-1", Name = "A different warehouse" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        var problem = await response.ReadProblemAsync();

        Assert.Equal("Depo kodu kullanılıyor.", problem.Title);
        Assert.Equal(InventoryErrorCodes.DuplicateCode, problem.Code);
    }

    [Fact]
    public async Task Archive_HidesTheWarehouseFromTheDefaultListAndRefusesFurtherChanges()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var warehouse = await CreateAsync(client, ValidRequest());

        using var archive = await client.PostEmptyAsync($"/api/inventory/warehouses/{warehouse.Id}/archive");

        Assert.Equal(HttpStatusCode.OK, archive.StatusCode);
        Assert.True((await archive.ReadAsync<WarehouseResponse>()).IsArchived);

        var visible = await ListAsync(client, "/api/inventory/warehouses");
        Assert.DoesNotContain(visible.Items, item => item.Id == warehouse.Id);

        var withArchived = await ListAsync(client, "/api/inventory/warehouses?includeArchived=true");
        Assert.Contains(withArchived.Items, item => item.Id == warehouse.Id);

        using var update = await client.PutJsonAsync(
            $"/api/inventory/warehouses/{warehouse.Id}",
            ValidRequest() with { Name = "Renamed" });

        Assert.Equal(HttpStatusCode.Conflict, update.StatusCode);
    }

    [Fact]
    public async Task Restore_ReturnsAnArchivedWarehouseToTheDefaultList()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var warehouse = await CreateAsync(client, ValidRequest());

        using var archive = await client.PostEmptyAsync($"/api/inventory/warehouses/{warehouse.Id}/archive");
        archive.EnsureSuccessStatusCode();

        using var restore = await client.PostEmptyAsync($"/api/inventory/warehouses/{warehouse.Id}/restore");

        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);
        Assert.False((await restore.ReadAsync<WarehouseResponse>()).IsArchived);

        var visible = await ListAsync(client, "/api/inventory/warehouses");
        Assert.Contains(visible.Items, item => item.Id == warehouse.Id);
    }

    [Fact]
    public async Task Restore_IsRefusedForAnActiveWarehouse()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var warehouse = await CreateAsync(client, ValidRequest());

        using var response = await client.PostEmptyAsync($"/api/inventory/warehouses/{warehouse.Id}/restore");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Get_ReturnsNotFound_ForAnUnknownIdentifier()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        using var response = await client.GetAsync(
            $"/api/inventory/warehouses/{Guid.CreateVersion7()}",
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static WarehouseWriteRequest ValidRequest() => new("WH-1", "Central Warehouse");

    internal static async Task<WarehouseResponse> CreateAsync(HttpClient client, WarehouseWriteRequest request)
    {
        using var response = await client.PostJsonAsync("/api/inventory/warehouses", request);

        response.EnsureSuccessStatusCode();

        return await response.ReadAsync<WarehouseResponse>();
    }

    private static async Task<PagedResult<WarehouseResponse>> ListAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        response.EnsureSuccessStatusCode();

        return await response.ReadAsync<PagedResult<WarehouseResponse>>();
    }
}
