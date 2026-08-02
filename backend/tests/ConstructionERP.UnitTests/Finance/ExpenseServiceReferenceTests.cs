using ConstructionERP.Application.Common;
using ConstructionERP.Application.Finance;
using ConstructionERP.Application.Parties;
using ConstructionERP.Application.Projects;
using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Parties;
using ConstructionERP.Domain.Projects;

namespace ConstructionERP.UnitTests.Finance;

/// <summary>
/// Application-level reference rules that the Expense entity cannot know on its own.
/// </summary>
public sealed class ExpenseServiceReferenceTests
{
    private static readonly DateTime Now = new(2026, 7, 30, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Create_RejectsAPartyWithoutSupplierOrSubcontractorRole()
    {
        var customer = Party.Create(
            "Boğaziçi İnşaat",
            PartyKind.Organization,
            [PartyRole.Customer],
            PartyContactDetails.None,
            Now);

        var service = CreateService(parties: [customer], projects: []);

        var result = await service.CreateAsync(new ExpenseWriteRequest(
            customer.Id,
            null,
            new DateOnly(2026, 7, 30),
            "Work",
            1_000m),
            TestContext.Current.CancellationToken);

        Assert.False(result.Succeeded);
        Assert.Equal(OperationErrorKind.Validation, result.Error!.Kind);
        Assert.Contains(
            "Supplier or Subcontractor",
            result.Error.ValidationErrors!["supplierPartyId"].Single(),
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Create_RejectsAnArchivedSupplier()
    {
        var supplier = Party.Create(
            "Anadolu Yapı",
            PartyKind.Organization,
            [PartyRole.Supplier],
            PartyContactDetails.None,
            Now);
        supplier.Archive(Now);

        var service = CreateService(parties: [supplier], projects: []);

        var result = await service.CreateAsync(new ExpenseWriteRequest(
            supplier.Id,
            null,
            new DateOnly(2026, 7, 30),
            "Work",
            1_000m),
            TestContext.Current.CancellationToken);

        Assert.False(result.Succeeded);
        Assert.Contains(
            "archived",
            result.Error!.ValidationErrors!["supplierPartyId"].Single(),
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Create_RejectsAnArchivedProject()
    {
        var supplier = Party.Create(
            "Anadolu Yapı",
            PartyKind.Organization,
            [PartyRole.Supplier],
            PartyContactDetails.None,
            Now);

        var project = Project.Create(new ProjectDetails("SITE-1", "Riverside"), Now);
        project.Archive(Now);

        var service = CreateService(parties: [supplier], projects: [project]);

        var result = await service.CreateAsync(new ExpenseWriteRequest(
            supplier.Id,
            project.Id,
            new DateOnly(2026, 7, 30),
            "Work",
            1_000m),
            TestContext.Current.CancellationToken);

        Assert.False(result.Succeeded);
        Assert.Contains(
            "archived",
            result.Error!.ValidationErrors!["projectId"].Single(),
            StringComparison.OrdinalIgnoreCase);
    }

    private static ExpenseService CreateService(
        IReadOnlyList<Party> parties,
        IReadOnlyList<Project> projects) =>
        new(
            new FakeExpenseRepository(),
            new FakePartyRepository(parties),
            new FakeProjectRepository(projects),
            new UnusedPaymentRepository(),
            new FixedTimeProvider(Now));

    private sealed class FixedTimeProvider(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utcNow);
    }

    private sealed class FakeExpenseRepository : IExpenseRepository
    {
        private readonly List<Expense> _expenses = [];

        public Task<PagedResult<ExpenseResponse>> SearchAsync(
            ExpenseSearchCriteria criteria,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ExpenseResponse?> FindResponseAsync(
            Guid id,
            CancellationToken cancellationToken = default)
        {
            var expense = _expenses.SingleOrDefault(item => item.Id == id);
            return Task.FromResult(expense is null ? null : ToResponse(expense));
        }

        public Task<Expense?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(_expenses.SingleOrDefault(item => item.Id == id));

        public Task<bool> ExpenseNumberExistsAsync(
            string expenseNumber,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(_expenses.Exists(item => item.ExpenseNumber == expenseNumber));

        public Task<int> CountMovementsForExpenseAsync(
            Guid expenseId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(0);

        public void Add(Expense expense) => _expenses.Add(expense);

        public Task SavePostAsync(
            Expense expense,
            FinancialMovement movement,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task SaveReversalAsync(
            Expense original,
            Expense reversal,
            FinancialMovement movement,
            CancellationToken cancellationToken = default)
        {
            _expenses.Add(reversal);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        private static ExpenseResponse ToResponse(Expense expense) =>
            new(
                expense.Id,
                expense.ExpenseNumber,
                expense.SupplierPartyId,
                null,
                expense.ProjectId,
                null,
                null,
                expense.ExpenseDate,
                expense.Description,
                expense.Amount,
                expense.Currency,
                expense.Status,
                expense.SourceType,
                expense.SourceDocumentId,
                expense.ReversalOfExpenseId,
                expense.CreatedAtUtc,
                expense.UpdatedAtUtc,
                expense.PostedAtUtc,
                expense.ReversedAtUtc);
    }

    private sealed class FakePartyRepository(IReadOnlyList<Party> parties) : IPartyRepository
    {
        public Task<PagedResult<PartyResponse>> SearchAsync(
            PartySearchCriteria criteria,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<PartyResponse?> FindResponseAsync(
            Guid id,
            CancellationToken cancellationToken = default) =>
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
            ProjectSearchCriteria criteria,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ProjectResponse?> FindResponseAsync(
            Guid id,
            CancellationToken cancellationToken = default) =>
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

    private sealed class UnusedPaymentRepository : ISupplierPaymentRepository
    {
        public Task<PagedResult<SupplierPaymentResponse>> SearchAsync(
            SupplierPaymentSearchCriteria criteria,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<SupplierPaymentResponse?> FindResponseAsync(
            Guid id,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<SupplierPayment?> FindAsync(
            Guid id,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> PaymentNumberExistsAsync(
            string paymentNumber,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(false);

        public Task<decimal> SumPostedPaymentAmountAsync(
            Guid expenseId,
            Guid? excludingPaymentId = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(0m);

        public Task<ExpenseSettlementSummary?> GetSettlementSummaryAsync(
            Guid expenseId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public void Add(SupplierPayment payment) => throw new NotSupportedException();

        public Task SavePostAsync(
            SupplierPayment payment,
            FinancialMovement movement,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task SaveReversalAsync(
            SupplierPayment original,
            SupplierPayment reversal,
            FinancialMovement movement,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
