using System.Net;
using ConstructionERP.Application.Common;
using ConstructionERP.Application.Parties;
using ConstructionERP.Application.Projects;
using ConstructionERP.Domain.Parties;
using ConstructionERP.Domain.Projects;
using ConstructionERP.IntegrationTests.Infrastructure;

namespace ConstructionERP.IntegrationTests;

[Collection(ApiCollectionDefinition.Name)]
public sealed class ProjectEndpointTests(PostgresDatabaseFixture database) : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await database.ResetApplicationDataAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData("GET", "/api/projects")]
    [InlineData("GET", "/api/projects/0198f2d0-0000-7000-8000-000000000000")]
    [InlineData("POST", "/api/projects")]
    [InlineData("PUT", "/api/projects/0198f2d0-0000-7000-8000-000000000000")]
    [InlineData("POST", "/api/projects/0198f2d0-0000-7000-8000-000000000000/archive")]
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

        var project = await CreateAsync(client, ValidRequest());

        using var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/projects/{project.Id}");
        request.Headers.Add("X-CSRF-TOKEN", await client.GetAntiforgeryTokenAsync());

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    [Fact]
    public async Task Create_StoresTheProjectAndDefaultsToDraft()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        using var response = await client.PostJsonAsync("/api/projects", ValidRequest() with
        {
            Location = "Ankara",
            StartDate = new DateOnly(2026, 8, 1),
            ExpectedEndDate = new DateOnly(2027, 8, 1),
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = await response.ReadAsync<ProjectResponse>();

        Assert.Equal("SITE-1", created.Code);
        Assert.Equal(ProjectStatus.Draft, created.Status);
        Assert.Equal($"/api/projects/{created.Id}", response.Headers.Location?.OriginalString);

        using var read = await client.GetAsync(
            $"/api/projects/{created.Id}",
            TestContext.Current.CancellationToken);

        var fetched = await read.ReadAsync<ProjectResponse>();

        Assert.Equal("Ankara", fetched.Location);
        Assert.Equal(new DateOnly(2026, 8, 1), fetched.StartDate);
        Assert.Null(fetched.CustomerPartyId);
    }

    [Fact]
    public async Task Create_RejectsADuplicateCode_IgnoringCase()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        await CreateAsync(client, ValidRequest() with { Code = "SITE-1" });

        using var response = await client.PostJsonAsync(
            "/api/projects",
            ValidRequest() with { Code = "site-1", Name = "A different project" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        var problem = await response.ReadProblemAsync();

        Assert.Equal("Duplicate project code.", problem.Title);
    }

    [Fact]
    public async Task Update_KeepsItsOwnCode_WithoutReportingAClash()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var project = await CreateAsync(client, ValidRequest());

        using var response = await client.PutJsonAsync(
            $"/api/projects/{project.Id}",
            ValidRequest() with { Name = "Riverside Tower II", Status = ProjectStatus.Active });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var updated = await response.ReadAsync<ProjectResponse>();

        Assert.Equal("Riverside Tower II", updated.Name);
        Assert.Equal(ProjectStatus.Active, updated.Status);
    }

    [Fact]
    public async Task Create_RejectsAnExpectedEndDateBeforeTheStartDate()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        using var response = await client.PostJsonAsync("/api/projects", ValidRequest() with
        {
            StartDate = new DateOnly(2026, 8, 1),
            ExpectedEndDate = new DateOnly(2026, 7, 1),
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await response.ReadProblemAsync()).Errors?.ContainsKey("expectedEndDate"));
    }

    [Fact]
    public async Task Create_AcceptsACustomerPartyThatHoldsTheCustomerRole()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var customer = await CreatePartyAsync(client, "Boğaziçi İnşaat", PartyRole.Customer);

        using var response = await client.PostJsonAsync(
            "/api/projects",
            ValidRequest() with { CustomerPartyId = customer.Id });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = await response.ReadAsync<ProjectResponse>();

        Assert.Equal(customer.Id, created.CustomerPartyId);
        Assert.Equal("Boğaziçi İnşaat", created.CustomerDisplayName);
    }

    [Fact]
    public async Task Create_RejectsACustomerPartyWithoutTheCustomerRole()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var supplier = await CreatePartyAsync(client, "Anadolu Yapı", PartyRole.Supplier);

        using var response = await client.PostJsonAsync(
            "/api/projects",
            ValidRequest() with { CustomerPartyId = supplier.Id });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var problem = await response.ReadProblemAsync();

        Assert.NotNull(problem.Errors);
        Assert.Contains(
            "Customer role",
            problem.Errors["customerPartyId"].Single(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Create_RejectsAnUnknownCustomerParty()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        using var response = await client.PostJsonAsync(
            "/api/projects",
            ValidRequest() with { CustomerPartyId = Guid.CreateVersion7() });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await response.ReadProblemAsync()).Errors?.ContainsKey("customerPartyId"));
    }

    [Fact]
    public async Task Create_RejectsAnArchivedCustomerParty()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var customer = await CreatePartyAsync(client, "Boğaziçi İnşaat", PartyRole.Customer);

        using var archive = await client.PostEmptyAsync($"/api/parties/{customer.Id}/archive");
        archive.EnsureSuccessStatusCode();

        using var response = await client.PostJsonAsync(
            "/api/projects",
            ValidRequest() with { CustomerPartyId = customer.Id });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(
            "archived",
            (await response.ReadProblemAsync()).Errors!["customerPartyId"].Single(),
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Archive_HidesTheProjectFromTheDefaultListAndRefusesFurtherChanges()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var project = await CreateAsync(client, ValidRequest());

        using var archive = await client.PostEmptyAsync($"/api/projects/{project.Id}/archive");

        Assert.Equal(HttpStatusCode.OK, archive.StatusCode);
        Assert.True((await archive.ReadAsync<ProjectResponse>()).IsArchived);

        var visible = await ListAsync(client, "/api/projects");
        Assert.DoesNotContain(visible.Items, item => item.Id == project.Id);

        var withArchived = await ListAsync(client, "/api/projects?includeArchived=true");
        Assert.Contains(withArchived.Items, item => item.Id == project.Id);

        using var update = await client.PutJsonAsync(
            $"/api/projects/{project.Id}",
            ValidRequest() with { Name = "Renamed" });

        Assert.Equal(HttpStatusCode.Conflict, update.StatusCode);
    }

    [Fact]
    public async Task Restore_ReturnsAnArchivedProjectToTheDefaultList()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var project = await CreateAsync(client, ValidRequest());

        using var archive = await client.PostEmptyAsync($"/api/projects/{project.Id}/archive");
        archive.EnsureSuccessStatusCode();

        using var restore = await client.PostEmptyAsync($"/api/projects/{project.Id}/restore");

        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);
        Assert.False((await restore.ReadAsync<ProjectResponse>()).IsArchived);

        var visible = await ListAsync(client, "/api/projects");
        Assert.Contains(visible.Items, item => item.Id == project.Id);
    }

    [Fact]
    public async Task Restore_IsRefusedForAnActiveProject()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var project = await CreateAsync(client, ValidRequest());

        using var response = await client.PostEmptyAsync($"/api/projects/{project.Id}/restore");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Get_ReturnsNotFound_ForAnUnknownIdentifier()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        using var response = await client.GetAsync(
            $"/api/projects/{Guid.CreateVersion7()}",
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task List_SearchesFiltersAndPaginates()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var customer = await CreatePartyAsync(client, "Boğaziçi İnşaat", PartyRole.Customer);

        await CreateAsync(client, new ProjectWriteRequest("SITE-1", "Riverside Tower"));
        await CreateAsync(client, new ProjectWriteRequest(
            "SITE-2", "Harbour Works", ProjectStatus.Active, customer.Id));
        await CreateAsync(client, new ProjectWriteRequest(
            "SITE-3", "Ring Road", ProjectStatus.Completed));

        var searched = await ListAsync(client, "/api/projects?search=harbour");
        Assert.Equal("SITE-2", Assert.Single(searched.Items).Code);

        var byStatus = await ListAsync(client, "/api/projects?status=Completed");
        Assert.Equal("SITE-3", Assert.Single(byStatus.Items).Code);

        var byCustomer = await ListAsync(client, $"/api/projects?customerPartyId={customer.Id}");
        Assert.Equal("SITE-2", Assert.Single(byCustomer.Items).Code);

        var firstPage = await ListAsync(client, "/api/projects?page=1&pageSize=2");
        Assert.Equal(3, firstPage.TotalCount);
        Assert.Equal(["SITE-1", "SITE-2"], firstPage.Items.Select(item => item.Code));

        var secondPage = await ListAsync(client, "/api/projects?page=2&pageSize=2");
        Assert.Equal("SITE-3", Assert.Single(secondPage.Items).Code);
    }

    [Fact]
    public async Task List_ClampsAnOutOfRangePageSize()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        await CreateAsync(client, ValidRequest());

        var result = await ListAsync(client, "/api/projects?page=0&pageSize=100000");

        Assert.Equal(1, result.Page);
        Assert.Equal(Pagination.MaxPageSize, result.PageSize);
    }

    private static ProjectWriteRequest ValidRequest() => new("SITE-1", "Riverside Tower");

    private static async Task<ProjectResponse> CreateAsync(
        HttpClient client,
        ProjectWriteRequest request)
    {
        using var response = await client.PostJsonAsync("/api/projects", request);

        response.EnsureSuccessStatusCode();

        return await response.ReadAsync<ProjectResponse>();
    }

    private static async Task<PartyResponse> CreatePartyAsync(
        HttpClient client,
        string displayName,
        PartyRole role)
    {
        using var response = await client.PostJsonAsync(
            "/api/parties",
            new PartyWriteRequest(displayName, PartyKind.Organization, [role]));

        response.EnsureSuccessStatusCode();

        return await response.ReadAsync<PartyResponse>();
    }

    private static async Task<PagedResult<ProjectResponse>> ListAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        response.EnsureSuccessStatusCode();

        return await response.ReadAsync<PagedResult<ProjectResponse>>();
    }
}
