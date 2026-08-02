using System.Net;
using ConstructionERP.Application.Common;
using ConstructionERP.Application.Inventory;
using ConstructionERP.IntegrationTests.Infrastructure;

namespace ConstructionERP.IntegrationTests;

[Collection(ApiCollectionDefinition.Name)]
public sealed class ProductEndpointTests(PostgresDatabaseFixture database) : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await database.ResetApplicationDataAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData("GET", "/api/inventory/products")]
    [InlineData("GET", "/api/inventory/products/0198f2d0-0000-7000-8000-000000000000")]
    [InlineData("POST", "/api/inventory/products")]
    [InlineData("PUT", "/api/inventory/products/0198f2d0-0000-7000-8000-000000000000")]
    [InlineData("POST", "/api/inventory/products/0198f2d0-0000-7000-8000-000000000000/archive")]
    public async Task EveryEndpoint_RejectsUnauthenticatedRequests(string method, string path)
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        using var response = method switch
        {
            "GET" => await client.GetAsync(path, TestContext.Current.CancellationToken),
            "PUT" => await client.PutJsonAsync(path, new ProductWriteRequest("CEM-42", "Portland Cement", Guid.CreateVersion7())),
            _ => await client.PostJsonAsync(path, new ProductWriteRequest("CEM-42", "Portland Cement", Guid.CreateVersion7())),
        };

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task HardDelete_IsNotExposed()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var unitOfMeasure = await UnitOfMeasureEndpointTests.CreateAsync(
            client,
            new UnitOfMeasureWriteRequest("KG", "Kilogram"));
        var product = await CreateAsync(client, ValidRequest(unitOfMeasure.Id));

        using var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/inventory/products/{product.Id}");
        request.Headers.Add("X-CSRF-TOKEN", await client.GetAntiforgeryTokenAsync());

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    [Fact]
    public async Task Create_StoresTheProductAndResolvesTheBaseUnitCode()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var unitOfMeasure = await UnitOfMeasureEndpointTests.CreateAsync(
            client,
            new UnitOfMeasureWriteRequest("KG", "Kilogram"));

        using var response = await client.PostJsonAsync(
            "/api/inventory/products",
            ValidRequest(unitOfMeasure.Id) with { Barcode = "1234567890" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = await response.ReadAsync<ProductResponse>();

        Assert.Equal("CEM-42", created.Code);
        Assert.Equal(unitOfMeasure.Id, created.BaseUnitOfMeasureId);
        Assert.Equal("KG", created.BaseUnitOfMeasureCode);
        Assert.Equal("1234567890", created.Barcode);
        Assert.False(created.IsArchived);
        Assert.Equal($"/api/inventory/products/{created.Id}", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Create_RejectsADuplicateCode_IgnoringCase()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var unitOfMeasure = await UnitOfMeasureEndpointTests.CreateAsync(
            client,
            new UnitOfMeasureWriteRequest("KG", "Kilogram"));

        await CreateAsync(client, ValidRequest(unitOfMeasure.Id) with { Code = "CEM-42" });

        using var response = await client.PostJsonAsync(
            "/api/inventory/products",
            ValidRequest(unitOfMeasure.Id) with { Code = "cem-42", Name = "A different product" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        var problem = await response.ReadProblemAsync();

        Assert.Equal("Ürün kodu kullanılıyor.", problem.Title);
        Assert.Equal(InventoryErrorCodes.DuplicateCode, problem.Code);
    }

    [Fact]
    public async Task Create_RejectsAnUnknownBaseUnitOfMeasure()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        using var response = await client.PostJsonAsync(
            "/api/inventory/products",
            ValidRequest(Guid.CreateVersion7()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await response.ReadProblemAsync()).Errors?.ContainsKey("baseUnitOfMeasureId"));
    }

    [Fact]
    public async Task Create_RejectsAnArchivedBaseUnitOfMeasure()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var unitOfMeasure = await UnitOfMeasureEndpointTests.CreateAsync(
            client,
            new UnitOfMeasureWriteRequest("KG", "Kilogram"));

        using var archive = await client.PostEmptyAsync($"/api/inventory/units-of-measure/{unitOfMeasure.Id}/archive");
        archive.EnsureSuccessStatusCode();

        using var response = await client.PostJsonAsync(
            "/api/inventory/products",
            ValidRequest(unitOfMeasure.Id));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.ReadProblemAsync();
        Assert.Equal(
            "Arşivlenmiş ölçü birimi ürüne atanamaz.",
            problem.Errors!["baseUnitOfMeasureId"].Single());
        Assert.Equal(InventoryErrorCodes.ArchivedUnit, problem.Code);
    }

    [Fact]
    public async Task Archive_HidesTheProductFromTheDefaultListAndRefusesFurtherChanges()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var unitOfMeasure = await UnitOfMeasureEndpointTests.CreateAsync(
            client,
            new UnitOfMeasureWriteRequest("KG", "Kilogram"));
        var product = await CreateAsync(client, ValidRequest(unitOfMeasure.Id));

        using var archive = await client.PostEmptyAsync($"/api/inventory/products/{product.Id}/archive");

        Assert.Equal(HttpStatusCode.OK, archive.StatusCode);
        Assert.True((await archive.ReadAsync<ProductResponse>()).IsArchived);

        var visible = await ListAsync(client, "/api/inventory/products");
        Assert.DoesNotContain(visible.Items, item => item.Id == product.Id);

        var withArchived = await ListAsync(client, "/api/inventory/products?includeArchived=true");
        Assert.Contains(withArchived.Items, item => item.Id == product.Id);

        using var update = await client.PutJsonAsync(
            $"/api/inventory/products/{product.Id}",
            ValidRequest(unitOfMeasure.Id) with { Name = "Renamed" });

        Assert.Equal(HttpStatusCode.Conflict, update.StatusCode);
    }

    [Fact]
    public async Task Restore_ReturnsAnArchivedProductToTheDefaultList()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var unitOfMeasure = await UnitOfMeasureEndpointTests.CreateAsync(
            client,
            new UnitOfMeasureWriteRequest("KG", "Kilogram"));
        var product = await CreateAsync(client, ValidRequest(unitOfMeasure.Id));

        using var archive = await client.PostEmptyAsync($"/api/inventory/products/{product.Id}/archive");
        archive.EnsureSuccessStatusCode();

        using var restore = await client.PostEmptyAsync($"/api/inventory/products/{product.Id}/restore");

        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);
        Assert.False((await restore.ReadAsync<ProductResponse>()).IsArchived);

        var visible = await ListAsync(client, "/api/inventory/products");
        Assert.Contains(visible.Items, item => item.Id == product.Id);
    }

    [Fact]
    public async Task Get_ReturnsNotFound_ForAnUnknownIdentifier()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        using var response = await client.GetAsync(
            $"/api/inventory/products/{Guid.CreateVersion7()}",
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static ProductWriteRequest ValidRequest(Guid baseUnitOfMeasureId) =>
        new("CEM-42", "Portland Cement", baseUnitOfMeasureId);

    private static async Task<ProductResponse> CreateAsync(HttpClient client, ProductWriteRequest request)
    {
        using var response = await client.PostJsonAsync("/api/inventory/products", request);

        response.EnsureSuccessStatusCode();

        return await response.ReadAsync<ProductResponse>();
    }

    private static async Task<PagedResult<ProductResponse>> ListAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        response.EnsureSuccessStatusCode();

        return await response.ReadAsync<PagedResult<ProductResponse>>();
    }
}
