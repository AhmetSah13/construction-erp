using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Parties;
using ConstructionERP.Domain.Projects;
using ConstructionERP.Infrastructure.Persistence;
using ConstructionERP.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ConstructionERP.IntegrationTests;

/// <summary>
/// Proves that the rules the application enforces are also enforced by PostgreSQL, so a code
/// path that bypasses the use-case services still cannot store a broken row.
/// </summary>
/// <remarks>
/// These tests write through the DbContext rather than the API on purpose: the point is what
/// the database refuses, not what the endpoint refuses.
/// </remarks>
[Collection(ApiCollectionDefinition.Name)]
public sealed class DatabaseConstraintTests(PostgresDatabaseFixture database) : IAsyncLifetime
{
    private static readonly DateTime Now = new(2026, 7, 30, 9, 0, 0, DateTimeKind.Utc);

    public async ValueTask InitializeAsync() => await database.ResetApplicationDataAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task ProjectCode_IsUnique_IgnoringCase()
    {
        await using var dbContext = CreateDbContext();

        dbContext.Projects.Add(Project.Create(new ProjectDetails("SITE-1", "Riverside Tower"), Now));
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        dbContext.Projects.Add(Project.Create(new ProjectDetails("site-1", "Harbour Works"), Now));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(
            () => dbContext.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Equal(
            PostgresErrorCodes.UniqueViolation,
            Assert.IsType<PostgresException>(exception.InnerException).SqlState);
    }

    [Fact]
    public async Task ProjectDates_AreRefusedWhenTheExpectedEndPrecedesTheStart()
    {
        await using var dbContext = CreateDbContext();

        var project = Project.Create(
            new ProjectDetails(
                "SITE-1",
                "Riverside Tower",
                StartDate: new DateOnly(2026, 8, 1),
                ExpectedEndDate: new DateOnly(2026, 9, 1)),
            Now);

        dbContext.Projects.Add(project);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Written with ExecuteUpdate so the entity's own guard is bypassed and the check
        // constraint is what has to refuse the change.
        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            dbContext.Projects
                .Where(candidate => candidate.Id == project.Id)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(
                        candidate => candidate.ExpectedEndDate,
                        new DateOnly(2026, 7, 1)),
                    TestContext.Current.CancellationToken));

        Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
        Assert.Contains(
            "CK_Projects_ExpectedEndDate_NotBeforeStartDate",
            exception.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task PartyRole_CannotBeStoredTwiceForTheSameParty()
    {
        await using var dbContext = CreateDbContext();

        var party = Party.Create(
            "Anadolu Yapı",
            PartyKind.Organization,
            [PartyRole.Supplier],
            PartyContactDetails.None,
            Now);

        dbContext.Parties.Add(party);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            dbContext.Database.ExecuteSqlAsync(
                $"""INSERT INTO "PartyRoles" ("PartyId", "Role") VALUES ({party.Id}, 'Supplier')""",
                TestContext.Current.CancellationToken));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, exception.SqlState);
    }

    [Fact]
    public async Task ProjectCustomer_MustReferenceAnExistingParty()
    {
        await using var dbContext = CreateDbContext();

        dbContext.Projects.Add(Project.Create(
            new ProjectDetails("SITE-1", "Riverside Tower", CustomerPartyId: Guid.CreateVersion7()),
            Now));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(
            () => dbContext.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Equal(
            PostgresErrorCodes.ForeignKeyViolation,
            Assert.IsType<PostgresException>(exception.InnerException).SqlState);
    }

    [Fact]
    public async Task Party_CannotBeDeletedWhileAProjectPointsAtIt()
    {
        await using var dbContext = CreateDbContext();

        var customer = Party.Create(
            "Boğaziçi İnşaat",
            PartyKind.Organization,
            [PartyRole.Customer],
            PartyContactDetails.None,
            Now);

        dbContext.Parties.Add(customer);
        dbContext.Projects.Add(Project.Create(
            new ProjectDetails("SITE-1", "Riverside Tower", CustomerPartyId: customer.Id),
            Now));

        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        // There is no hard-delete endpoint; this proves the database would refuse one anyway.
        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            dbContext.Database.ExecuteSqlAsync(
                $"""DELETE FROM "Parties" WHERE "Id" = {customer.Id}""",
                TestContext.Current.CancellationToken));

        // ON DELETE RESTRICT reports restrict_violation rather than the generic
        // foreign_key_violation a NO ACTION constraint would raise.
        Assert.Equal(PostgresErrorCodes.RestrictViolation, exception.SqlState);
    }

    [Fact]
    public async Task PartyRoles_AreRemovedWithTheirParty()
    {
        await using var dbContext = CreateDbContext();

        var party = Party.Create(
            "Cemil Usta",
            PartyKind.Person,
            [PartyRole.Subcontractor, PartyRole.Other],
            PartyContactDetails.None,
            Now);

        dbContext.Parties.Add(party);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var stored = await dbContext.Parties
            .Include(candidate => candidate.RoleAssignments)
            .AsNoTracking()
            .SingleAsync(candidate => candidate.Id == party.Id, TestContext.Current.CancellationToken);

        Assert.Equal(2, stored.RoleAssignments.Count);
        Assert.Equal([PartyRole.Subcontractor, PartyRole.Other], stored.Roles.Order());
    }

    [Fact]
    public async Task CustomerReceivableNumber_IsRejectedByPostgreSqlUniqueConstraint()
    {
        await using var dbContext = CreateDbContext();
        var customer = CreateCustomer();
        dbContext.Parties.Add(customer);
        dbContext.CustomerReceivables.Add(CustomerReceivable.CreateDraft(
            Guid.CreateVersion7(), ReceivableDetails(customer.Id), "REC-DUPLICATE", Now));
        dbContext.CustomerReceivables.Add(CustomerReceivable.CreateDraft(
            Guid.CreateVersion7(), ReceivableDetails(customer.Id), "REC-DUPLICATE", Now));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(
            () => dbContext.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Equal(PostgresErrorCodes.UniqueViolation,
            Assert.IsType<PostgresException>(exception.InnerException).SqlState);
    }

    [Fact]
    public async Task CustomerCollectionNumber_IsRejectedByPostgreSqlUniqueConstraint()
    {
        await using var dbContext = CreateDbContext();
        var customer = CreateCustomer();
        var account = FinancialAccount.Create(
            new FinancialAccountDetails("BANK-DUP", "Duplicate test bank", FinancialAccountType.Bank),
            Now);
        var receivable = CustomerReceivable.CreateDraft(
            Guid.CreateVersion7(), ReceivableDetails(customer.Id), "REC-COLLECTION-DUP", Now);
        dbContext.AddRange(customer, account, receivable);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);
        var details = new CustomerCollectionDetails(receivable.Id, customer.Id, account.Id,
            new DateOnly(2026, 7, 30), "Duplicate", 10m);
        dbContext.CustomerCollections.Add(CustomerCollection.CreateDraft(
            Guid.CreateVersion7(), details, "COL-DUPLICATE", Now));
        dbContext.CustomerCollections.Add(CustomerCollection.CreateDraft(
            Guid.CreateVersion7(), details, "COL-DUPLICATE", Now));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(
            () => dbContext.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Equal(PostgresErrorCodes.UniqueViolation,
            Assert.IsType<PostgresException>(exception.InnerException).SqlState);
    }

    [Fact]
    public async Task FinancialMovementPositionType_IsRequiredAndHasNoDatabaseDefault()
    {
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT column_default, is_nullable
            FROM information_schema.columns
            WHERE table_schema = 'public'
              AND table_name = 'FinancialMovements'
              AND column_name = 'PositionType'
            """;
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);

        Assert.True(await reader.ReadAsync(TestContext.Current.CancellationToken));
        Assert.True(await reader.IsDBNullAsync(0, TestContext.Current.CancellationToken));
        Assert.Equal("NO", reader.GetString(1));
    }

    private static Party CreateCustomer() => Party.Create(
        "Constraint Customer", PartyKind.Organization, [PartyRole.Customer],
        PartyContactDetails.None, Now);

    private static CustomerReceivableDetails ReceivableDetails(Guid customerId) => new(
        customerId, null, new DateOnly(2026, 7, 30), null, "Constraint receivable", 100m);

    private ConstructionErpDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<ConstructionErpDbContext>()
            .UseNpgsql(database.ConnectionString)
            .Options);
}
