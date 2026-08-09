using System.Net;
using ConstructionERP.Application.Common;
using ConstructionERP.Application.Inventory;
using ConstructionERP.IntegrationTests.Infrastructure;

namespace ConstructionERP.IntegrationTests;

[Collection(ApiCollectionDefinition.Name)]
public sealed class UnitOfMeasureEndpointTests(PostgresDatabaseFixture database) : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await database.ResetApplicationDataAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData("GET", "/api/inventory/units-of-measure")]
    [InlineData("GET", "/api/inventory/units-of-measure/0198f2d0-0000-7000-8000-000000000000")]
    [InlineData("POST", "/api/inventory/units-of-measure")]
    [InlineData("PUT", "/api/inventory/units-of-measure/0198f2d0-0000-7000-8000-000000000000")]
    [InlineData("POST", "/api/inventory/units-of-measure/0198f2d0-0000-7000-8000-000000000000/archive")]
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

        var unitOfMeasure = await CreateAsync(client, ValidRequest());

        using var request = new HttpRequestMessage(
            HttpMethod.Delete,
            $"/api/inventory/units-of-measure/{unitOfMeasure.Id}");
        request.Headers.Add("X-CSRF-TOKEN", await client.GetAntiforgeryTokenAsync());

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    [Fact]
    public async Task Create_StoresTheUnitOfMeasure()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        using var response = await client.PostJsonAsync("/api/inventory/units-of-measure", ValidRequest());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = await response.ReadAsync<UnitOfMeasureResponse>();

        Assert.Equal("KG", created.Code);
        Assert.False(created.IsArchived);
        Assert.Equal(
            $"/api/inventory/units-of-measure/{created.Id}",
            response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Create_RejectsADuplicateCode_IgnoringCase()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        await CreateAsync(client, ValidRequest() with { Code = "KG" });

        using var response = await client.PostJsonAsync(
            "/api/inventory/units-of-measure",
            ValidRequest() with { Code = "kg", Name = "A different unit" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        var problem = await response.ReadProblemAsync();

        Assert.Equal("Ölçü birimi kodu kullanılıyor.", problem.Title);
        Assert.Equal(InventoryErrorCodes.DuplicateCode, problem.Code);
    }

    [Fact]
    public async Task Update_KeepsItsOwnCode_WithoutReportingAClash()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var unitOfMeasure = await CreateAsync(client, ValidRequest());

        using var response = await client.PutJsonAsync(
            $"/api/inventory/units-of-measure/{unitOfMeasure.Id}",
            ValidRequest() with { Name = "Kilogram (renamed)" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var updated = await response.ReadAsync<UnitOfMeasureResponse>();

        Assert.Equal("Kilogram (renamed)", updated.Name);
    }

    [Fact]
    public async Task Archive_HidesTheUnitFromTheDefaultListAndRefusesFurtherChanges()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var unitOfMeasure = await CreateAsync(client, ValidRequest());

        using var archive = await client.PostEmptyAsync($"/api/inventory/units-of-measure/{unitOfMeasure.Id}/archive");

        Assert.Equal(HttpStatusCode.OK, archive.StatusCode);
        Assert.True((await archive.ReadAsync<UnitOfMeasureResponse>()).IsArchived);

        var visible = await ListAsync(client, "/api/inventory/units-of-measure");
        Assert.DoesNotContain(visible.Items, item => item.Id == unitOfMeasure.Id);

        var withArchived = await ListAsync(client, "/api/inventory/units-of-measure?includeArchived=true");
        Assert.Contains(withArchived.Items, item => item.Id == unitOfMeasure.Id);

        using var update = await client.PutJsonAsync(
            $"/api/inventory/units-of-measure/{unitOfMeasure.Id}",
            ValidRequest() with { Name = "Renamed" });

        Assert.Equal(HttpStatusCode.Conflict, update.StatusCode);
    }

    [Fact]
    public async Task Restore_ReturnsAnArchivedUnitToTheDefaultList()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var unitOfMeasure = await CreateAsync(client, ValidRequest());

        using var archive = await client.PostEmptyAsync($"/api/inventory/units-of-measure/{unitOfMeasure.Id}/archive");
        archive.EnsureSuccessStatusCode();

        using var restore = await client.PostEmptyAsync($"/api/inventory/units-of-measure/{unitOfMeasure.Id}/restore");

        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);
        Assert.False((await restore.ReadAsync<UnitOfMeasureResponse>()).IsArchived);

        var visible = await ListAsync(client, "/api/inventory/units-of-measure");
        Assert.Contains(visible.Items, item => item.Id == unitOfMeasure.Id);
    }

    [Fact]
    public async Task Restore_IsRefusedForAnActiveUnit()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var unitOfMeasure = await CreateAsync(client, ValidRequest());

        using var response = await client.PostEmptyAsync($"/api/inventory/units-of-measure/{unitOfMeasure.Id}/restore");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Get_ReturnsNotFound_ForAnUnknownIdentifier()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        using var response = await client.GetAsync(
            $"/api/inventory/units-of-measure/{Guid.CreateVersion7()}",
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static UnitOfMeasureWriteRequest ValidRequest() => new("KG", "Kilogram");

    internal static async Task<UnitOfMeasureResponse> CreateAsync(
        HttpClient client,
        UnitOfMeasureWriteRequest request)
    {
        using var response = await client.PostJsonAsync("/api/inventory/units-of-measure", request);

        response.EnsureSuccessStatusCode();

        return await response.ReadAsync<UnitOfMeasureResponse>();
    }

    private static async Task<PagedResult<UnitOfMeasureResponse>> ListAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        response.EnsureSuccessStatusCode();

        return await response.ReadAsync<PagedResult<UnitOfMeasureResponse>>();
    }
}
