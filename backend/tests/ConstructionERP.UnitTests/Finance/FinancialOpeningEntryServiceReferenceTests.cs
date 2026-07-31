using ConstructionERP.Application.Common;
using ConstructionERP.Application.Finance;
using ConstructionERP.Application.Parties;
using ConstructionERP.Application.Projects;
using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Parties;
using ConstructionERP.Domain.Projects;

namespace ConstructionERP.UnitTests.Finance;

/// <summary>
/// Reference rules the opening-entry aggregate cannot know on its own: which role the party
/// must hold, whether the target is archived, and whether the currency matches the account.
/// </summary>
public sealed class FinancialOpeningEntryServiceReferenceTests
{
    private static readonly DateTime Now = new(2026, 7, 31, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly OpeningDate = new(2026, 1, 1);

    [Fact]
    public async Task SupplierOpening_RejectsAPartyWithoutSupplierOrSubcontractorRole()
    {
        var customer = CreateParty([PartyRole.Customer]);
        var service = CreateService(parties: [customer]);

        var result = await service.CreateAsync(
            PartyRequest(FinancialOpeningEntryType.SupplierPayable, customer.Id, 100_000m),
            TestContext.Current.CancellationToken);

        Assert.False(result.Succeeded);
        Assert.Equal(OperationErrorKind.Validation, result.Error!.Kind);
        Assert.Contains(
            "Supplier or Subcontractor",
            result.Error.ValidationErrors!["supplierPartyId"].Single(),
            StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(PartyRole.Supplier)]
    [InlineData(PartyRole.Subcontractor)]
    public async Task SupplierOpening_AcceptsSupplierAndSubcontractorRoles(PartyRole role)
    {
        var supplier = CreateParty([role]);
        var service = CreateService(parties: [supplier]);

        var result = await service.CreateAsync(
            PartyRequest(FinancialOpeningEntryType.SupplierPayable, supplier.Id, 100_000m),
            TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task CustomerOpening_RejectsAPartyWithoutTheCustomerRole()
    {
        var supplier = CreateParty([PartyRole.Supplier]);
        var service = CreateService(parties: [supplier]);

        var result = await service.CreateAsync(
            PartyRequest(FinancialOpeningEntryType.CustomerReceivable, supplier.Id, 100_000m),
            TestContext.Current.CancellationToken);

        Assert.False(result.Succeeded);
        Assert.Contains(
            "Customer role",
            result.Error!.ValidationErrors!["customerPartyId"].Single(),
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task PartyOpening_RejectsAnArchivedParty()
    {
        var supplier = CreateParty([PartyRole.Supplier]);
        supplier.Archive(Now);
        var service = CreateService(parties: [supplier]);

        var result = await service.CreateAsync(
            PartyRequest(FinancialOpeningEntryType.SupplierPayable, supplier.Id, 100_000m),
            TestContext.Current.CancellationToken);

        Assert.False(result.Succeeded);
        Assert.Contains(
            "archived",
            result.Error!.ValidationErrors!["supplierPartyId"].Single(),
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task PartyOpening_RejectsAnArchivedProject()
    {
        var supplier = CreateParty([PartyRole.Supplier]);
        var project = Project.Create(new ProjectDetails("SITE-1", "Riverside"), Now);
        project.Archive(Now);
        var service = CreateService(parties: [supplier], projects: [project]);

        var result = await service.CreateAsync(
            PartyRequest(FinancialOpeningEntryType.SupplierPayable, supplier.Id, 100_000m)
                with { ProjectId = project.Id },
            TestContext.Current.CancellationToken);

        Assert.False(result.Succeeded);
        Assert.Contains(
            "archived",
            result.Error!.ValidationErrors!["projectId"].Single(),
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AccountOpening_RejectsAnArchivedFinancialAccount()
    {
        var account = CreateAccount();
        account.Archive(Now);
        var service = CreateService(accounts: [account]);

        var result = await service.CreateAsync(
            AccountRequest(account.Id, 50_000m),
            TestContext.Current.CancellationToken);

        Assert.False(result.Succeeded);
        Assert.Contains(
            "archived",
            result.Error!.ValidationErrors!["financialAccountId"].Single(),
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AccountOpening_RejectsAnAccountThatDoesNotExist()
    {
        var service = CreateService();

        var result = await service.CreateAsync(
            AccountRequest(Guid.CreateVersion7(), 50_000m),
            TestContext.Current.CancellationToken);

        Assert.False(result.Succeeded);
        Assert.Contains(
            "does not exist",
            result.Error!.ValidationErrors!["financialAccountId"].Single(),
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AccountOpening_AcceptsANegativeOpeningPosition()
    {
        var account = CreateAccount();
        var service = CreateService(accounts: [account]);

        var result = await service.CreateAsync(
            AccountRequest(account.Id, -25_000m),
            TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        Assert.Equal(-25_000m, result.Value.Amount);
    }

    [Fact]
    public async Task Update_RefusesAPostedEntry()
    {
        var supplier = CreateParty([PartyRole.Supplier]);
        var service = CreateService(parties: [supplier]);
        var created = await service.CreateAsync(
            PartyRequest(FinancialOpeningEntryType.SupplierPayable, supplier.Id, 100_000m),
            TestContext.Current.CancellationToken);
        await service.PostAsync(created.Value.Id, TestContext.Current.CancellationToken);

        var result = await service.UpdateAsync(
            created.Value.Id,
            PartyRequest(FinancialOpeningEntryType.SupplierPayable, supplier.Id, 1m),
            TestContext.Current.CancellationToken);

        Assert.False(result.Succeeded);
        Assert.Equal(OperationErrorKind.Conflict, result.Error!.Kind);
    }

    [Fact]
    public async Task Post_RefusesAnEntryWhoseTargetWasArchivedAfterTheDraftWasWritten()
    {
        var supplier = CreateParty([PartyRole.Supplier]);
        var service = CreateService(parties: [supplier]);
        var created = await service.CreateAsync(
            PartyRequest(FinancialOpeningEntryType.SupplierPayable, supplier.Id, 100_000m),
            TestContext.Current.CancellationToken);

        supplier.Archive(Now.AddMinutes(1));
        var result = await service.PostAsync(created.Value.Id, TestContext.Current.CancellationToken);

        Assert.False(result.Succeeded);
        Assert.Equal(OperationErrorKind.Validation, result.Error!.Kind);
    }

    [Fact]
    public async Task Reverse_RefusesADraftAndThenAllowsExactlyOneReversal()
    {
        var supplier = CreateParty([PartyRole.Supplier]);
        var service = CreateService(parties: [supplier]);
        var created = await service.CreateAsync(
            PartyRequest(FinancialOpeningEntryType.SupplierPayable, supplier.Id, 100_000m),
            TestContext.Current.CancellationToken);

        var draftReversal = await service.ReverseAsync(
            created.Value.Id, TestContext.Current.CancellationToken);
        Assert.False(draftReversal.Succeeded);
        Assert.Equal(OperationErrorKind.Conflict, draftReversal.Error!.Kind);

        await service.PostAsync(created.Value.Id, TestContext.Current.CancellationToken);
        var first = await service.ReverseAsync(created.Value.Id, TestContext.Current.CancellationToken);
        var second = await service.ReverseAsync(created.Value.Id, TestContext.Current.CancellationToken);

        Assert.True(first.Succeeded);
        Assert.False(second.Succeeded);
        Assert.Equal(OperationErrorKind.Conflict, second.Error!.Kind);
    }

    private static FinancialOpeningEntryWriteRequest PartyRequest(
        FinancialOpeningEntryType type, Guid partyId, decimal amount) =>
        new(type, partyId, null, null, OpeningDate, "Opening balance at onboarding", amount);

    private static FinancialOpeningEntryWriteRequest AccountRequest(Guid accountId, decimal amount) =>
        new(FinancialOpeningEntryType.FinancialAccountBalance, null, accountId, null, OpeningDate,
            "Bank opening position at onboarding", amount);

    private static Party CreateParty(IReadOnlyList<PartyRole> roles) => Party.Create(
        "Onboarding party", PartyKind.Organization, roles, PartyContactDetails.None, Now);

    private static FinancialAccount CreateAccount() => FinancialAccount.Create(
        new FinancialAccountDetails("BANK-1", "Opening bank", FinancialAccountType.Bank), Now);

    private static FinancialOpeningEntryService CreateService(
        IReadOnlyList<Party>? parties = null,
        IReadOnlyList<Project>? projects = null,
        IReadOnlyList<FinancialAccount>? accounts = null) =>
        new(
            new FakeOpeningEntryRepository(),
            new FakePartyRepository(parties ?? []),
            new FakeProjectRepository(projects ?? []),
            new FakeFinancialAccountRepository(accounts ?? []),
            new FixedTimeProvider(Now));

    private sealed class FixedTimeProvider(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utcNow);
    }

    /// <summary>
    /// An in-memory stand-in that models the lifecycle and the movement ledger, so the service's
    /// own sequencing can be asserted without a database.
    /// </summary>
    private sealed class FakeOpeningEntryRepository : IFinancialOpeningEntryRepository
    {
        private readonly List<FinancialOpeningEntry> _entries = [];
        private readonly List<FinancialMovement> _movements = [];

        public Task<PagedResult<FinancialOpeningEntryResponse>> SearchAsync(
            FinancialOpeningEntrySearchCriteria criteria,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<FinancialOpeningEntryResponse?> FindResponseAsync(
            Guid id, CancellationToken cancellationToken = default)
        {
            var entry = _entries.SingleOrDefault(item => item.Id == id);
            return Task.FromResult(entry is null ? null : ToResponse(entry));
        }

        public Task<FinancialOpeningEntry?> FindAsync(
            Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(_entries.SingleOrDefault(item => item.Id == id));

        public Task<bool> OpeningNumberExistsAsync(
            string openingNumber, CancellationToken cancellationToken = default) =>
            Task.FromResult(_entries.Exists(item => item.OpeningNumber == openingNumber));

        public Task<bool> ActiveAccountOpeningExistsAsync(
            Guid financialAccountId,
            string currency,
            Guid? excludingEntryId = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(_entries.Exists(item =>
                item.Type == FinancialOpeningEntryType.FinancialAccountBalance
                && item.FinancialAccountId == financialAccountId
                && item.Currency == currency
                && item.IsActivePostedOpening
                && item.Id != excludingEntryId));

        public Task<OpeningEntrySettlementSummary?> GetSettlementSummaryAsync(
            Guid openingEntryId, CancellationToken cancellationToken = default)
        {
            var entry = _entries.SingleOrDefault(item => item.Id == openingEntryId);

            return Task.FromResult(entry is null
                ? null
                : new OpeningEntrySettlementSummary(entry.Id, entry.Type, entry.Amount, 0m, 0m,
                    entry.Amount, false, entry.Currency));
        }

        public Task<decimal> SumPostedSettlementAmountAsync(
            Guid openingEntryId,
            Guid? excludingSettlementId = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(0m);

        public Task<bool> HasActivePostedSettlementsAsync(
            Guid openingEntryId, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);

        public void Add(FinancialOpeningEntry entry) => _entries.Add(entry);

        public Task SavePostAsync(
            FinancialOpeningEntry entry,
            FinancialMovement movement,
            CancellationToken cancellationToken = default)
        {
            _movements.Add(movement);
            return Task.CompletedTask;
        }

        public Task SaveReversalAsync(
            FinancialOpeningEntry original,
            FinancialOpeningEntry reversal,
            FinancialMovement movement,
            CancellationToken cancellationToken = default)
        {
            _entries.Add(reversal);
            _movements.Add(movement);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        private static FinancialOpeningEntryResponse ToResponse(FinancialOpeningEntry entry) =>
            new(entry.Id, entry.OpeningNumber, entry.Type, entry.PartyId, null,
                entry.FinancialAccountId, null, null, entry.ProjectId, null, null,
                entry.OpeningDate, entry.Description, entry.Amount, entry.Currency, entry.Status,
                entry.ReversalOfOpeningEntryId, entry.CreatedAtUtc, entry.UpdatedAtUtc,
                entry.PostedAtUtc, entry.ReversedAtUtc);
    }

    private sealed class FakePartyRepository(IReadOnlyList<Party> parties) : IPartyRepository
    {
        public Task<PagedResult<PartyResponse>> SearchAsync(
            PartySearchCriteria criteria, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<PartyResponse?> FindResponseAsync(
            Guid id, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Party?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(parties.SingleOrDefault(party => party.Id == id));

        public void Add(Party party) => throw new NotSupportedException();

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeProjectRepository(IReadOnlyList<Project> projects) : IProjectRepository
    {
        public Task<PagedResult<ProjectResponse>> SearchAsync(
            ProjectSearchCriteria criteria, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ProjectResponse?> FindResponseAsync(
            Guid id, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Project?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(projects.SingleOrDefault(project => project.Id == id));

        public Task<bool> CodeExistsAsync(
            string code,
            Guid? excludedProjectId = null,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public void Add(Project project) => throw new NotSupportedException();

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeFinancialAccountRepository(IReadOnlyList<FinancialAccount> accounts)
        : IFinancialAccountRepository
    {
        public Task<PagedResult<FinancialAccountResponse>> SearchAsync(
            FinancialAccountSearchCriteria criteria, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<FinancialAccountResponse?> FindResponseAsync(
            Guid id, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<FinancialAccount?> FindAsync(
            Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(accounts.SingleOrDefault(account => account.Id == id));

        public Task<bool> CodeExistsAsync(
            string code,
            Guid? excludedAccountId = null,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public void Add(FinancialAccount account) => throw new NotSupportedException();

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
