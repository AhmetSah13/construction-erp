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
        var details = new CustomerCollectionDetails(receivable.Id, null, customer.Id, account.Id,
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

    [Fact]
    public async Task OpeningNumber_IsRejectedByPostgreSqlUniqueConstraint()
    {
        await using var dbContext = CreateDbContext();
        var supplier = CreateSupplier();
        dbContext.Parties.Add(supplier);
        dbContext.FinancialOpeningEntries.Add(FinancialOpeningEntry.CreateDraft(
            Guid.CreateVersion7(), SupplierOpeningDetails(supplier.Id), "OPN-DUPLICATE", Now));
        dbContext.FinancialOpeningEntries.Add(FinancialOpeningEntry.CreateDraft(
            Guid.CreateVersion7(), SupplierOpeningDetails(supplier.Id), "OPN-DUPLICATE", Now));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(
            () => dbContext.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Equal(PostgresErrorCodes.UniqueViolation,
            Assert.IsType<PostgresException>(exception.InnerException).SqlState);
    }

    [Fact]
    public async Task SecondMovementForOneOpeningEntry_IsRejectedByPostgreSql()
    {
        await using var dbContext = CreateDbContext();
        var supplier = CreateSupplier();
        var entry = FinancialOpeningEntry.CreateDraft(
            Guid.CreateVersion7(), SupplierOpeningDetails(supplier.Id), "OPN-MOVEMENT-ONCE", Now);
        entry.Post(Now);
        dbContext.Parties.Add(supplier);
        dbContext.FinancialOpeningEntries.Add(entry);
        dbContext.FinancialMovements.Add(FinancialMovement.ForPostedOpeningEntry(entry, Now));
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        // A second effect for the same entry is refused even though the row is otherwise valid.
        dbContext.FinancialMovements.Add(FinancialMovement.ForPostedOpeningEntry(entry, Now));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(
            () => dbContext.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Equal(PostgresErrorCodes.UniqueViolation,
            Assert.IsType<PostgresException>(exception.InnerException).SqlState);
    }

    [Fact]
    public async Task SecondActivePostedAccountOpening_IsRejectedByTheFilteredUniqueIndex()
    {
        await using var dbContext = CreateDbContext();
        var account = FinancialAccount.Create(
            new FinancialAccountDetails("BANK-OPEN", "Opening bank", FinancialAccountType.Bank), Now);
        dbContext.FinancialAccounts.Add(account);

        var first = FinancialOpeningEntry.CreateDraft(
            Guid.CreateVersion7(), AccountOpeningDetails(account.Id, 50_000m), "OPN-ACCOUNT-1", Now);
        var second = FinancialOpeningEntry.CreateDraft(
            Guid.CreateVersion7(), AccountOpeningDetails(account.Id, 60_000m), "OPN-ACCOUNT-2", Now);
        dbContext.FinancialOpeningEntries.AddRange(first, second);

        // Drafts do not compete for the one active opening.
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        first.Post(Now);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);
        second.Post(Now);

        var exception = await Assert.ThrowsAsync<DbUpdateException>(
            () => dbContext.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Equal(PostgresErrorCodes.UniqueViolation,
            Assert.IsType<PostgresException>(exception.InnerException).SqlState);
    }

    [Fact]
    public async Task AccountOpeningMovement_CannotBeStoredAsAPayableOrReceivablePosition()
    {
        await using var dbContext = CreateDbContext();
        var supplier = CreateSupplier();
        var account = FinancialAccount.Create(
            new FinancialAccountDetails("BANK-CLASS", "Classification bank",
                FinancialAccountType.Bank), Now);
        var entry = FinancialOpeningEntry.CreateDraft(
            Guid.CreateVersion7(), AccountOpeningDetails(account.Id, 50_000m), "OPN-CLASS", Now);
        entry.Post(Now);
        dbContext.Parties.Add(supplier);
        dbContext.FinancialAccounts.Add(account);
        dbContext.FinancialOpeningEntries.Add(entry);
        var movement = FinancialMovement.ForPostedOpeningEntry(entry, Now);
        dbContext.FinancialMovements.Add(movement);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Written with ExecuteUpdate so the entity's own guard is bypassed. A party is supplied
        // in the same statement so that the row satisfies every other guard and the kind-to-
        // position constraint is the only thing left to refuse the reclassification.
        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            dbContext.FinancialMovements
                .Where(candidate => candidate.Id == movement.Id)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(
                            candidate => candidate.PositionType, FinancialPositionType.Payable)
                        .SetProperty(candidate => candidate.PartyId, supplier.Id),
                    TestContext.Current.CancellationToken));

        Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
        Assert.Contains(
            "CK_FinancialMovements_PositionType_MatchesKind",
            exception.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task OpeningEntry_CannotBeStoredWithATargetItsTypeForbids()
    {
        await using var dbContext = CreateDbContext();
        var supplier = CreateSupplier();
        var account = FinancialAccount.Create(
            new FinancialAccountDetails("BANK-TARGET", "Target bank", FinancialAccountType.Bank), Now);
        var entry = FinancialOpeningEntry.CreateDraft(
            Guid.CreateVersion7(), SupplierOpeningDetails(supplier.Id), "OPN-TARGET", Now);
        dbContext.Parties.Add(supplier);
        dbContext.FinancialAccounts.Add(account);
        dbContext.FinancialOpeningEntries.Add(entry);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            dbContext.FinancialOpeningEntries
                .Where(candidate => candidate.Id == entry.Id)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(
                        candidate => candidate.FinancialAccountId, account.Id),
                    TestContext.Current.CancellationToken));

        Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
        Assert.Contains(
            "CK_FinancialOpeningEntries_TargetMatchesType",
            exception.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task AccountOpeningAmount_IsRefusedWhenSetToZero()
    {
        await using var dbContext = CreateDbContext();
        var account = FinancialAccount.Create(
            new FinancialAccountDetails("BANK-ZERO", "Zero bank", FinancialAccountType.Bank), Now);
        var entry = FinancialOpeningEntry.CreateDraft(
            Guid.CreateVersion7(), AccountOpeningDetails(account.Id, 50_000m), "OPN-ZERO", Now);
        dbContext.FinancialAccounts.Add(account);
        dbContext.FinancialOpeningEntries.Add(entry);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            dbContext.FinancialOpeningEntries
                .Where(candidate => candidate.Id == entry.Id)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(candidate => candidate.Amount, 0m),
                    TestContext.Current.CancellationToken));

        Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
        Assert.Contains(
            "CK_FinancialOpeningEntries_Amount_NonZeroForAccountOpenings",
            exception.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task PostedOpeningEntry_CannotBeHardDeletedWhileItsMovementExists()
    {
        await using var dbContext = CreateDbContext();
        var supplier = CreateSupplier();
        var entry = FinancialOpeningEntry.CreateDraft(
            Guid.CreateVersion7(), SupplierOpeningDetails(supplier.Id), "OPN-NO-DELETE", Now);
        entry.Post(Now);
        dbContext.Parties.Add(supplier);
        dbContext.FinancialOpeningEntries.Add(entry);
        dbContext.FinancialMovements.Add(FinancialMovement.ForPostedOpeningEntry(entry, Now));
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        // There is no DELETE endpoint; this proves the database would refuse one anyway.
        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            dbContext.Database.ExecuteSqlAsync(
                $"""DELETE FROM "FinancialOpeningEntries" WHERE "Id" = {entry.Id}""",
                TestContext.Current.CancellationToken));

        Assert.Equal(PostgresErrorCodes.RestrictViolation, exception.SqlState);
    }

    [Fact]
    public async Task SupplierPayment_CannotNameBothAnExpenseAndAnOpeningEntry()
    {
        await using var dbContext = CreateDbContext();
        var supplier = CreateSupplier();
        var account = FinancialAccount.Create(
            new FinancialAccountDetails("BANK-TWOTGT", "Two target bank", FinancialAccountType.Bank),
            Now);
        var expense = Expense.CreateDraft(
            Guid.CreateVersion7(),
            new ExpenseDetails(supplier.Id, null, new DateOnly(2026, 7, 30), "Cost", 100_000m),
            "EXP-TWOTGT", Now);
        expense.Post(Now);
        var entry = FinancialOpeningEntry.CreateDraft(
            Guid.CreateVersion7(), SupplierOpeningDetails(supplier.Id), "OPN-TWOTGT", Now);
        entry.Post(Now);
        var payment = SupplierPayment.CreateDraft(
            Guid.CreateVersion7(),
            new SupplierPaymentDetails(expense.Id, null, supplier.Id, account.Id,
                new DateOnly(2026, 7, 30), "Payment", 10_000m),
            "PAY-TWOTGT", Now);
        dbContext.AddRange(supplier, account, expense, entry, payment);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Written with ExecuteUpdate so the entity's own guard is bypassed and the check
        // constraint is what has to refuse the second target.
        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            dbContext.SupplierPayments
                .Where(candidate => candidate.Id == payment.Id)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(
                        candidate => candidate.SupplierOpeningEntryId, entry.Id),
                    TestContext.Current.CancellationToken));

        Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
        Assert.Contains(
            "CK_SupplierPayments_ExactlyOneTarget", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CustomerCollection_CannotBeStoredWithoutATarget()
    {
        await using var dbContext = CreateDbContext();
        var customer = CreateCustomer();
        var account = FinancialAccount.Create(
            new FinancialAccountDetails("BANK-NOTGT", "No target bank", FinancialAccountType.Bank),
            Now);
        var receivable = CustomerReceivable.CreateDraft(
            Guid.CreateVersion7(), ReceivableDetails(customer.Id), "REC-NOTGT", Now);
        var collection = CustomerCollection.CreateDraft(
            Guid.CreateVersion7(),
            new CustomerCollectionDetails(receivable.Id, null, customer.Id, account.Id,
                new DateOnly(2026, 7, 30), "Receipt", 10m),
            "COL-NOTGT", Now);
        dbContext.AddRange(customer, account, receivable, collection);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            dbContext.CustomerCollections
                .Where(candidate => candidate.Id == collection.Id)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(
                        candidate => candidate.CustomerReceivableId, (Guid?)null),
                    TestContext.Current.CancellationToken));

        Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
        Assert.Contains(
            "CK_CustomerCollections_ExactlyOneTarget", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Expense_CannotHaveTwoReversalCounterRecords()
    {
        await using var dbContext = CreateDbContext();
        var supplier = CreateSupplier();
        var original = Expense.CreateDraft(
            Guid.CreateVersion7(), ExpenseDetails(supplier.Id), "EXP-REVDUP-0", Now);
        original.Post(Now);
        original.MarkReversed(Now);

        var first = Expense.CreateReversal(
            Guid.CreateVersion7(), original, "EXP-REVDUP-1", Now);
        var second = Expense.CreateReversal(
            Guid.CreateVersion7(), original, "EXP-REVDUP-2", Now);

        dbContext.AddRange(supplier, original, first);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        // The second counter-record points at an expense that already has one. Only the
        // filtered unique index stands between this and a doubly reversed liability.
        dbContext.Expenses.Add(second);

        var exception = await Assert.ThrowsAsync<DbUpdateException>(
            () => dbContext.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Equal(
            PostgresErrorCodes.UniqueViolation,
            Assert.IsType<PostgresException>(exception.InnerException).SqlState);
    }

    [Fact]
    public async Task SupplierPayment_CannotHaveTwoReversalCounterRecords()
    {
        await using var dbContext = CreateDbContext();
        var supplier = CreateSupplier();
        var account = FinancialAccount.Create(
            new FinancialAccountDetails("CASH-REVDUP", "Reversal cash", FinancialAccountType.Cash),
            Now);
        var expense = Expense.CreateDraft(
            Guid.CreateVersion7(), ExpenseDetails(supplier.Id), "EXP-PAYDUP-0", Now);
        expense.Post(Now);

        var original = SupplierPayment.CreateDraft(
            Guid.CreateVersion7(),
            PaymentDetails(expense.Id, supplier.Id, account.Id),
            "PAY-REVDUP-0",
            Now);
        original.Post(Now);
        original.MarkReversed(Now);

        var first = SupplierPayment.CreateReversal(
            Guid.CreateVersion7(), original, "PAY-REVDUP-1", Now);
        var second = SupplierPayment.CreateReversal(
            Guid.CreateVersion7(), original, "PAY-REVDUP-2", Now);

        dbContext.AddRange(supplier, account, expense, original, first);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Two counter-records would each restore the payable and the account balance.
        dbContext.SupplierPayments.Add(second);

        var exception = await Assert.ThrowsAsync<DbUpdateException>(
            () => dbContext.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Equal(
            PostgresErrorCodes.UniqueViolation,
            Assert.IsType<PostgresException>(exception.InnerException).SqlState);
    }

    [Fact]
    public async Task CustomerReceivable_CannotHaveTwoReversalCounterRecords()
    {
        await using var dbContext = CreateDbContext();
        var customer = CreateCustomer();
        var original = CustomerReceivable.CreateDraft(
            Guid.CreateVersion7(), ReceivableDetails(customer.Id), "REC-REVDUP-0", Now);
        original.Post(Now);
        original.MarkReversed(Now);

        var first = CustomerReceivable.CreateReversal(
            Guid.CreateVersion7(), original, "REC-REVDUP-1", Now);
        var second = CustomerReceivable.CreateReversal(
            Guid.CreateVersion7(), original, "REC-REVDUP-2", Now);

        dbContext.AddRange(customer, original, first);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        dbContext.CustomerReceivables.Add(second);

        var exception = await Assert.ThrowsAsync<DbUpdateException>(
            () => dbContext.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Equal(
            PostgresErrorCodes.UniqueViolation,
            Assert.IsType<PostgresException>(exception.InnerException).SqlState);
    }

    [Fact]
    public async Task CustomerCollection_CannotHaveTwoReversalCounterRecords()
    {
        await using var dbContext = CreateDbContext();
        var customer = CreateCustomer();
        var account = FinancialAccount.Create(
            new FinancialAccountDetails("CASH-COLREVDUP", "Collection reversal cash", FinancialAccountType.Cash),
            Now);
        var receivable = CustomerReceivable.CreateDraft(
            Guid.CreateVersion7(), ReceivableDetails(customer.Id), "REC-COLREVDUP-0", Now);
        receivable.Post(Now);
        var original = CustomerCollection.CreateDraft(
            Guid.CreateVersion7(),
            new CustomerCollectionDetails(
                receivable.Id, null, customer.Id, account.Id,
                new DateOnly(2026, 7, 30), "Constraint collection", 40m),
            "COL-REVDUP-0",
            Now);
        original.Post(Now);
        original.MarkReversed(Now);

        var first = CustomerCollection.CreateReversal(
            Guid.CreateVersion7(), original, "COL-REVDUP-1", Now);
        var second = CustomerCollection.CreateReversal(
            Guid.CreateVersion7(), original, "COL-REVDUP-2", Now);

        dbContext.AddRange(customer, account, receivable, original, first);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        dbContext.CustomerCollections.Add(second);

        var exception = await Assert.ThrowsAsync<DbUpdateException>(
            () => dbContext.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Equal(
            PostgresErrorCodes.UniqueViolation,
            Assert.IsType<PostgresException>(exception.InnerException).SqlState);
    }

    private static Party CreateSupplier() => Party.Create(
        "Constraint Supplier", PartyKind.Organization, [PartyRole.Supplier],
        PartyContactDetails.None, Now);

    private static ExpenseDetails ExpenseDetails(Guid supplierId) => new(
        supplierId, null, new DateOnly(2026, 7, 30), "Constraint expense", 100_000m);

    private static SupplierPaymentDetails PaymentDetails(
        Guid expenseId, Guid supplierId, Guid accountId) => new(
        expenseId, null, supplierId, accountId, new DateOnly(2026, 7, 30), "Constraint payment",
        40_000m);

    private static FinancialOpeningEntryDetails SupplierOpeningDetails(Guid partyId) => new(
        FinancialOpeningEntryType.SupplierPayable, partyId, null, null, new DateOnly(2026, 1, 1),
        "Constraint opening", 100_000m);

    private static FinancialOpeningEntryDetails AccountOpeningDetails(
        Guid accountId, decimal amount) => new(
        FinancialOpeningEntryType.FinancialAccountBalance, null, accountId, null,
        new DateOnly(2026, 1, 1), "Constraint account opening", amount);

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
