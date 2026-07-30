using System.Net;
using ConstructionERP.Application.Common;
using ConstructionERP.Application.Parties;
using ConstructionERP.Domain.Parties;
using ConstructionERP.IntegrationTests.Infrastructure;

namespace ConstructionERP.IntegrationTests;

[Collection(ApiCollectionDefinition.Name)]
public sealed class PartyEndpointTests(PostgresDatabaseFixture database) : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await database.ResetApplicationDataAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData("GET", "/api/parties")]
    [InlineData("GET", "/api/parties/0198f2d0-0000-7000-8000-000000000000")]
    [InlineData("POST", "/api/parties")]
    [InlineData("PUT", "/api/parties/0198f2d0-0000-7000-8000-000000000000")]
    [InlineData("POST", "/api/parties/0198f2d0-0000-7000-8000-000000000000/archive")]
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

        var party = await CreateAsync(client, ValidRequest());

        using var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/parties/{party.Id}");
        request.Headers.Add("X-CSRF-TOKEN", await client.GetAntiforgeryTokenAsync());

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    [Fact]
    public async Task Create_StoresThePartyAndReturnsItsLocation()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        using var response = await client.PostJsonAsync("/api/parties", ValidRequest() with
        {
            Roles = [PartyRole.Supplier, PartyRole.Subcontractor],
            TaxNumber = "1234567890",
            Email = "info@anadolu.test",
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = await response.ReadAsync<PartyResponse>();

        Assert.NotEqual(Guid.Empty, created.Id);
        Assert.Equal($"/api/parties/{created.Id}", response.Headers.Location?.OriginalString);
        Assert.Equal([PartyRole.Supplier, PartyRole.Subcontractor], created.Roles);
        Assert.False(created.IsArchived);

        using var read = await client.GetAsync(
            $"/api/parties/{created.Id}",
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);

        var fetched = await read.ReadAsync<PartyResponse>();

        Assert.Equal(created.Id, fetched.Id);
        Assert.Equal("1234567890", fetched.TaxNumber);
        Assert.Equal(PartyKind.Organization, fetched.Kind);
    }

    [Fact]
    public async Task Create_RejectsAPartyWithoutARole()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        using var response = await client.PostJsonAsync(
            "/api/parties",
            ValidRequest() with { Roles = [] });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var problem = await response.ReadProblemAsync();

        Assert.NotNull(problem.Errors);
        Assert.True(problem.Errors.ContainsKey("roles"));
    }

    [Fact]
    public async Task Create_RejectsADuplicateRole()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        using var response = await client.PostJsonAsync(
            "/api/parties",
            ValidRequest() with { Roles = [PartyRole.Supplier, PartyRole.Supplier] });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await response.ReadProblemAsync()).Errors?.ContainsKey("roles"));
    }

    [Fact]
    public async Task Get_ReturnsNotFound_ForAnUnknownIdentifier()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        using var response = await client.GetAsync(
            $"/api/parties/{Guid.CreateVersion7()}",
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Update_ReplacesTheRolesAndTheContactDetails()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var party = await CreateAsync(client, ValidRequest());

        using var response = await client.PutJsonAsync($"/api/parties/{party.Id}", new PartyWriteRequest(
            "Anadolu Yapı A.Ş.",
            PartyKind.Organization,
            [PartyRole.Customer],
            Phone: "+90 312 000 00 00"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var updated = await response.ReadAsync<PartyResponse>();

        Assert.Equal("Anadolu Yapı A.Ş.", updated.DisplayName);
        Assert.Equal([PartyRole.Customer], updated.Roles);
        Assert.Equal("+90 312 000 00 00", updated.Phone);
        Assert.True(updated.UpdatedAtUtc >= updated.CreatedAtUtc);
    }

    [Fact]
    public async Task Archive_HidesThePartyFromTheDefaultListButKeepsTheRecord()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var party = await CreateAsync(client, ValidRequest());

        using var archive = await client.PostEmptyAsync($"/api/parties/{party.Id}/archive");

        Assert.Equal(HttpStatusCode.OK, archive.StatusCode);
        Assert.True((await archive.ReadAsync<PartyResponse>()).IsArchived);

        var visible = await ListAsync(client, "/api/parties");
        Assert.DoesNotContain(visible.Items, item => item.Id == party.Id);

        var withArchived = await ListAsync(client, "/api/parties?includeArchived=true");
        Assert.Contains(withArchived.Items, item => item.Id == party.Id);

        // The row itself is still there and still readable directly.
        using var read = await client.GetAsync(
            $"/api/parties/{party.Id}",
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
    }

    [Fact]
    public async Task Update_IsRefusedForAnArchivedParty()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var party = await CreateAsync(client, ValidRequest());

        using var archive = await client.PostEmptyAsync($"/api/parties/{party.Id}/archive");
        archive.EnsureSuccessStatusCode();

        using var response = await client.PutJsonAsync(
            $"/api/parties/{party.Id}",
            ValidRequest() with { DisplayName = "Renamed" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Archive_IsRefusedTwice()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var party = await CreateAsync(client, ValidRequest());

        using var first = await client.PostEmptyAsync($"/api/parties/{party.Id}/archive");
        using var second = await client.PostEmptyAsync($"/api/parties/{party.Id}/archive");

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Restore_ReturnsAnArchivedPartyToTheDefaultList()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var party = await CreateAsync(client, ValidRequest());

        using var archive = await client.PostEmptyAsync($"/api/parties/{party.Id}/archive");
        archive.EnsureSuccessStatusCode();

        using var restore = await client.PostEmptyAsync($"/api/parties/{party.Id}/restore");

        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);
        Assert.False((await restore.ReadAsync<PartyResponse>()).IsArchived);

        var visible = await ListAsync(client, "/api/parties");
        Assert.Contains(visible.Items, item => item.Id == party.Id);
    }

    [Fact]
    public async Task Restore_IsRefusedForAnActiveParty()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var party = await CreateAsync(client, ValidRequest());

        using var response = await client.PostEmptyAsync($"/api/parties/{party.Id}/restore");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task List_SearchesFiltersAndPaginates()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        await CreateAsync(client, new PartyWriteRequest(
            "Anadolu Yapı", PartyKind.Organization, [PartyRole.Supplier]));
        await CreateAsync(client, new PartyWriteRequest(
            "Boğaziçi İnşaat", PartyKind.Organization, [PartyRole.Customer]));
        await CreateAsync(client, new PartyWriteRequest(
            "Cemil Usta", PartyKind.Person, [PartyRole.Subcontractor]));

        var searched = await ListAsync(client, "/api/parties?search=usta");
        Assert.Equal(1, searched.TotalCount);
        Assert.Equal("Cemil Usta", searched.Items.Single().DisplayName);

        // The search is case-insensitive, which is what ILIKE buys over LIKE.
        var lowercased = await ListAsync(client, "/api/parties?search=ANADOLU");
        Assert.Equal(1, lowercased.TotalCount);

        var byRole = await ListAsync(client, "/api/parties?role=Customer");
        Assert.Equal("Boğaziçi İnşaat", Assert.Single(byRole.Items).DisplayName);

        var byKind = await ListAsync(client, "/api/parties?kind=Person");
        Assert.Equal("Cemil Usta", Assert.Single(byKind.Items).DisplayName);

        var firstPage = await ListAsync(client, "/api/parties?page=1&pageSize=2");
        Assert.Equal(3, firstPage.TotalCount);
        Assert.Equal(2, firstPage.Items.Count);
        Assert.Equal(["Anadolu Yapı", "Boğaziçi İnşaat"], firstPage.Items.Select(item => item.DisplayName));

        var secondPage = await ListAsync(client, "/api/parties?page=2&pageSize=2");
        Assert.Equal(3, secondPage.TotalCount);
        Assert.Equal("Cemil Usta", Assert.Single(secondPage.Items).DisplayName);
    }

    [Fact]
    public async Task List_TreatsAWildcardInTheSearchTermAsALiteral()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        await CreateAsync(client, ValidRequest() with { DisplayName = "Anadolu Yapı" });

        var result = await ListAsync(client, "/api/parties?search=%25");

        Assert.Equal(0, result.TotalCount);
    }

    private static PartyWriteRequest ValidRequest() =>
        new("Anadolu Yapı", PartyKind.Organization, [PartyRole.Supplier]);

    private static async Task<PartyResponse> CreateAsync(HttpClient client, PartyWriteRequest request)
    {
        using var response = await client.PostJsonAsync("/api/parties", request);

        response.EnsureSuccessStatusCode();

        return await response.ReadAsync<PartyResponse>();
    }

    private static async Task<PagedResult<PartyResponse>> ListAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        response.EnsureSuccessStatusCode();

        return await response.ReadAsync<PagedResult<PartyResponse>>();
    }
}
