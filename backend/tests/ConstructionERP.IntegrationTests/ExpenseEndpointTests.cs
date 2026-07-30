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
public sealed class ExpenseEndpointTests(PostgresDatabaseFixture database) : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await database.ResetApplicationDataAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData("GET", "/api/expenses")]
    [InlineData("GET", "/api/expenses/0198f2d0-0000-7000-8000-000000000000")]
    [InlineData("POST", "/api/expenses")]
    [InlineData("PUT", "/api/expenses/0198f2d0-0000-7000-8000-000000000000")]
    [InlineData("POST", "/api/expenses/0198f2d0-0000-7000-8000-000000000000/post")]
    [InlineData("POST", "/api/expenses/0198f2d0-0000-7000-8000-000000000000/reverse")]
    public async Task EveryEndpoint_RejectsUnauthenticatedRequests(string method, string path)
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        var draftBody = new ExpenseWriteRequest(
            Guid.CreateVersion7(),
            null,
            new DateOnly(2026, 7, 30),
            "Unauthenticated",
            1_000m);

        using var response = method switch
        {
            "GET" => await client.GetAsync(path, TestContext.Current.CancellationToken),
            "PUT" => await client.PutJsonAsync(path, draftBody),
            "POST" when path.EndsWith("/post", StringComparison.Ordinal)
                || path.EndsWith("/reverse", StringComparison.Ordinal)
                => await client.PostEmptyAsync(path),
            _ => await client.PostJsonAsync(path, draftBody),
        };

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task HardDelete_IsNotExposed()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var expense = await CreateDraftAsync(client);

        using var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/expenses/{expense.Id}");
        request.Headers.Add("X-CSRF-TOKEN", await client.GetAntiforgeryTokenAsync());

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    [Fact]
    public async Task CreateAndUpdate_WorkForDraftExpenses()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var supplier = await CreateSupplierAsync(client);
        var project = await CreateProjectAsync(client);

        using var create = await client.PostJsonAsync(
            "/api/expenses",
            new ExpenseWriteRequest(
                supplier.Id,
                project.Id,
                new DateOnly(2026, 7, 30),
                "Cement delivery",
                100_000m));

        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        var created = await create.ReadAsync<ExpenseResponse>();

        Assert.Equal(ExpenseStatus.Draft, created.Status);
        Assert.StartsWith("EXP-", created.ExpenseNumber, StringComparison.Ordinal);
        Assert.Equal(100_000m, created.Amount);
        Assert.Equal(Currencies.Try, created.Currency);
        Assert.Equal(supplier.DisplayName, created.SupplierDisplayName);
        Assert.Equal(project.Code, created.ProjectCode);

        using var update = await client.PutJsonAsync(
            $"/api/expenses/{created.Id}",
            new ExpenseWriteRequest(
                supplier.Id,
                project.Id,
                new DateOnly(2026, 7, 31),
                "Cement delivery revised",
                40_000m));

        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        var updated = await update.ReadAsync<ExpenseResponse>();

        Assert.Equal(40_000m, updated.Amount);
        Assert.Equal("Cement delivery revised", updated.Description);
        Assert.Equal(new DateOnly(2026, 7, 31), updated.ExpenseDate);
        Assert.Equal(ExpenseStatus.Draft, updated.Status);
    }

    [Fact]
    public async Task Post_CreatesExactlyOneLiabilityMovement()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var expense = await CreateDraftAsync(client, amount: 100_000m);

        using var post = await client.PostEmptyAsync($"/api/expenses/{expense.Id}/post");

        Assert.Equal(HttpStatusCode.OK, post.StatusCode);

        var posted = await post.ReadAsync<ExpenseResponse>();

        Assert.Equal(ExpenseStatus.Posted, posted.Status);
        Assert.NotNull(posted.PostedAtUtc);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();

        var movements = await db.FinancialMovements
            .AsNoTracking()
            .Where(movement => movement.ExpenseId == expense.Id)
            .ToListAsync(TestContext.Current.CancellationToken);

        var movement = Assert.Single(movements);
        Assert.Equal(FinancialMovementKind.SupplierExpenseLiability, movement.Kind);
        Assert.Equal(100_000m, movement.SignedAmount);
        Assert.Equal(expense.SupplierPartyId, movement.PartyId);
        Assert.Equal(expense.ProjectId, movement.ProjectId);
    }

    [Fact]
    public async Task Post_Twice_FailsWithoutCreatingASecondMovement()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var expense = await CreateDraftAsync(client);

        using var first = await client.PostEmptyAsync($"/api/expenses/{expense.Id}/post");
        using var second = await client.PostEmptyAsync($"/api/expenses/{expense.Id}/post");

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();

        var count = await db.FinancialMovements.CountAsync(
            movement => movement.ExpenseId == expense.Id,
            TestContext.Current.CancellationToken);

        Assert.Equal(1, count);
    }

    [Fact]
    public async Task Update_IsRefusedForAPostedExpense()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var expense = await CreateDraftAsync(client);

        using var post = await client.PostEmptyAsync($"/api/expenses/{expense.Id}/post");
        post.EnsureSuccessStatusCode();

        using var update = await client.PutJsonAsync(
            $"/api/expenses/{expense.Id}",
            await ValidRequestAsync(client, amount: 1m));

        Assert.Equal(HttpStatusCode.Conflict, update.StatusCode);
    }

    [Fact]
    public async Task Reverse_CreatesAnOppositeMovementAndCounterRecord()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var expense = await CreateDraftAsync(client, amount: 100_000m);

        using var post = await client.PostEmptyAsync($"/api/expenses/{expense.Id}/post");
        post.EnsureSuccessStatusCode();

        using var reverse = await client.PostEmptyAsync($"/api/expenses/{expense.Id}/reverse");

        Assert.Equal(HttpStatusCode.OK, reverse.StatusCode);

        var reversed = await reverse.ReadAsync<ExpenseResponse>();

        Assert.Equal(ExpenseStatus.Reversed, reversed.Status);
        Assert.NotNull(reversed.ReversedAtUtc);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();

        var counter = await db.Expenses
            .AsNoTracking()
            .SingleAsync(
                item => item.ReversalOfExpenseId == expense.Id,
                TestContext.Current.CancellationToken);

        Assert.Equal(ExpenseStatus.Posted, counter.Status);
        Assert.Equal(100_000m, counter.Amount);

        var opposite = await db.FinancialMovements
            .AsNoTracking()
            .SingleAsync(
                movement => movement.ExpenseId == counter.Id,
                TestContext.Current.CancellationToken);

        Assert.Equal(FinancialMovementKind.SupplierExpenseLiabilityReversal, opposite.Kind);
        Assert.Equal(-100_000m, opposite.SignedAmount);
    }

    [Fact]
    public async Task Reverse_Twice_Fails()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var expense = await CreateDraftAsync(client);

        using var post = await client.PostEmptyAsync($"/api/expenses/{expense.Id}/post");
        post.EnsureSuccessStatusCode();

        using var first = await client.PostEmptyAsync($"/api/expenses/{expense.Id}/reverse");
        using var second = await client.PostEmptyAsync($"/api/expenses/{expense.Id}/reverse");

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task DuplicateExpenseNumber_IsRejectedByTheDatabase()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var first = await CreateDraftAsync(client);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();

        var supplierId = first.SupplierPartyId;
        var duplicateId = Guid.CreateVersion7();

        await Assert.ThrowsAnyAsync<Exception>(async () =>
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO "Expenses"
                 ("Id", "ExpenseNumber", "SupplierPartyId", "ProjectId", "ExpenseDate", "Description",
                  "Amount", "Currency", "Status", "ReversalOfExpenseId", "CreatedAtUtc", "UpdatedAtUtc",
                  "PostedAtUtc", "ReversedAtUtc")
                 VALUES
                 ({duplicateId}, {first.ExpenseNumber}, {supplierId}, NULL, DATE '2026-07-30',
                  'Duplicate number', 10.00, 'TRY', 'Draft', NULL,
                  TIMESTAMPTZ '2026-07-30 10:00:00+00', TIMESTAMPTZ '2026-07-30 10:00:00+00',
                  NULL, NULL);
                 """,
                TestContext.Current.CancellationToken);
        });
    }

    [Fact]
    public async Task Post_RollsBackWhenTheLiabilityMovementCannotBeWritten()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var expense = await CreateDraftAsync(client, amount: 12_345.67m);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();
            var movementId = Guid.CreateVersion7();

            // Pre-claim the unique (ExpenseId, Kind) slot so posting cannot insert its movement.
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO "FinancialMovements"
                 ("Id", "PartyId", "ProjectId", "PositionType", "Kind", "SignedAmount", "Currency",
                  "ExpenseId", "Description", "ValueDate", "RecordedAtUtc")
                 VALUES
                 ({movementId}, {expense.SupplierPartyId}, {expense.ProjectId},
                  'Payable', 'SupplierExpenseLiability', 1.00, 'TRY', {expense.Id},
                  'Blocking movement', DATE '2026-07-30', TIMESTAMPTZ '2026-07-30 10:00:00+00');
                 """,
                TestContext.Current.CancellationToken);
        }

        using var post = await client.PostEmptyAsync($"/api/expenses/{expense.Id}/post");

        Assert.Equal(HttpStatusCode.Conflict, post.StatusCode);

        using var read = await client.GetAsync(
            $"/api/expenses/{expense.Id}",
            TestContext.Current.CancellationToken);

        var stillDraft = await read.ReadAsync<ExpenseResponse>();

        Assert.Equal(ExpenseStatus.Draft, stillDraft.Status);
        Assert.Null(stillDraft.PostedAtUtc);

        await using var verifyScope = factory.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();

        var movementCount = await verifyDb.FinancialMovements.CountAsync(
            movement => movement.ExpenseId == expense.Id,
            TestContext.Current.CancellationToken);

        Assert.Equal(1, movementCount);
    }

    [Fact]
    public async Task List_SearchesFiltersAndPaginates()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        var supplier = await CreateSupplierAsync(client, "Anadolu Yapı");
        var otherSupplier = await CreateSupplierAsync(client, "Öz Beton");
        var project = await CreateProjectAsync(client);

        var cement = await CreateDraftAsync(
            client,
            supplier.Id,
            project.Id,
            "Cement delivery",
            10_000m,
            new DateOnly(2026, 7, 1));
        await CreateDraftAsync(
            client,
            otherSupplier.Id,
            null,
            "Steel rods",
            20_000m,
            new DateOnly(2026, 7, 15));
        var posted = await CreateDraftAsync(
            client,
            supplier.Id,
            project.Id,
            "Posted sand",
            30_000m,
            new DateOnly(2026, 8, 1));

        using var post = await client.PostEmptyAsync($"/api/expenses/{posted.Id}/post");
        post.EnsureSuccessStatusCode();

        var searched = await ListAsync(client, "/api/expenses?search=cement");
        Assert.Equal(cement.Id, Assert.Single(searched.Items).Id);

        var bySupplier = await ListAsync(client, $"/api/expenses?supplierPartyId={supplier.Id}");
        Assert.Equal(2, bySupplier.Items.Count);

        var byProject = await ListAsync(client, $"/api/expenses?projectId={project.Id}");
        Assert.Equal(2, byProject.Items.Count);

        var byStatus = await ListAsync(client, "/api/expenses?status=Posted");
        Assert.Equal(posted.Id, Assert.Single(byStatus.Items).Id);

        var byDate = await ListAsync(
            client,
            "/api/expenses?fromDate=2026-07-10&toDate=2026-07-20");
        Assert.Equal("Steel rods", Assert.Single(byDate.Items).Description);

        var page = await ListAsync(client, "/api/expenses?page=1&pageSize=2");
        Assert.Equal(2, page.Items.Count);
        Assert.Equal(3, page.TotalCount);
        Assert.Equal(2, page.TotalPages);
    }

    private static async Task<ExpenseResponse> CreateDraftAsync(
        HttpClient client,
        decimal amount = 100_000m)
    {
        var request = await ValidRequestAsync(client, amount);
        return await CreateDraftAsync(
            client,
            request.SupplierPartyId!.Value,
            request.ProjectId,
            request.Description!,
            amount,
            request.ExpenseDate!.Value);
    }

    private static async Task<ExpenseResponse> CreateDraftAsync(
        HttpClient client,
        Guid supplierPartyId,
        Guid? projectId,
        string description,
        decimal amount,
        DateOnly expenseDate)
    {
        using var response = await client.PostJsonAsync(
            "/api/expenses",
            new ExpenseWriteRequest(
                supplierPartyId,
                projectId,
                expenseDate,
                description,
                amount));

        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<ExpenseResponse>();
    }

    private static async Task<ExpenseWriteRequest> ValidRequestAsync(
        HttpClient client,
        decimal amount = 100_000m)
    {
        var supplier = await CreateSupplierAsync(client);
        var project = await CreateProjectAsync(client);

        return new ExpenseWriteRequest(
            supplier.Id,
            project.Id,
            new DateOnly(2026, 7, 30),
            "Site materials",
            amount);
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

    private static async Task<ProjectResponse> CreateProjectAsync(HttpClient client)
    {
        using var response = await client.PostJsonAsync(
            "/api/projects",
            new ProjectWriteRequest(
                $"SITE-{Guid.NewGuid():N}"[..12],
                "Riverside Tower",
                ProjectStatus.Active));

        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<ProjectResponse>();
    }

    private static async Task<PagedResult<ExpenseResponse>> ListAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<PagedResult<ExpenseResponse>>();
    }
}
