using ConstructionERP.Application.Common;
using ConstructionERP.Application.Finance;
using ConstructionERP.Application.Parties;
using ConstructionERP.Application.Projects;
using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Parties;
using ConstructionERP.Domain.Projects;

namespace ConstructionERP.UnitTests.Finance;

public sealed class ExpenseReversalPaymentIntegrityTests
{
    private static readonly DateTime Now = new(2026, 7, 30, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Reverse_IsRefusedWhilePostedPaymentsRemain()
    {
        var expense = CreatePostedExpense();
        var expenses = new FakeExpenseRepository(expense);
        var service = CreateService(expenses, postedPaymentAmount: 40_000m);

        var result = await service.ReverseAsync(expense.Id, TestContext.Current.CancellationToken);

        Assert.False(result.Succeeded);
        Assert.Equal(OperationErrorKind.Conflict, result.Error!.Kind);
        Assert.Equal("Expense has active payments.", result.Error.Title);
        Assert.Contains("Reverse those payments", result.Error.Detail, StringComparison.Ordinal);
        Assert.Equal(ExpenseStatus.Posted, expense.Status);
        Assert.Empty(expenses.SavedReversals);
    }

    [Fact]
    public async Task Reverse_IsAllowedWhenPostedPaymentAmountIsZero()
    {
        var expense = CreatePostedExpense();
        var expenses = new FakeExpenseRepository(expense);
        var service = CreateService(expenses, postedPaymentAmount: 0m);

        var result = await service.ReverseAsync(expense.Id, TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        Assert.Equal(ExpenseStatus.Reversed, expense.Status);
        Assert.Single(expenses.SavedReversals);
    }

    private static Expense CreatePostedExpense()
    {
        var id = Guid.CreateVersion7();
        var expense = Expense.CreateDraft(
            id,
            new ExpenseDetails(
                Guid.Parse("0198f2d0-0000-7000-8000-000000000401"),
                null,
                new DateOnly(2026, 7, 30),
                "Materials",
                100_000m),
            Expense.GenerateExpenseNumber(Now, id),
            Now);
        expense.Post(Now.AddMinutes(1));
        return expense;
    }

    private static ExpenseService CreateService(
        FakeExpenseRepository expenses,
        decimal postedPaymentAmount) =>
        new(
            expenses,
            new UnusedPartyRepository(),
            new UnusedProjectRepository(),
            new FakePaymentRepository(postedPaymentAmount),
            new FixedTimeProvider(Now));

    private sealed class FixedTimeProvider(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utcNow);
    }

    private sealed class FakeExpenseRepository(Expense expense) : IExpenseRepository
    {
        private readonly List<Expense> _expenses = [expense];

        public List<(Expense Original, Expense Reversal, FinancialMovement Movement)> SavedReversals
        {
            get;
        } = [];

        public Task<PagedResult<ExpenseResponse>> SearchAsync(
            ExpenseSearchCriteria criteria,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ExpenseResponse?> FindResponseAsync(
            Guid id,
            CancellationToken cancellationToken = default)
        {
            var match = _expenses.SingleOrDefault(item => item.Id == id);
            return Task.FromResult(match is null ? null : ToResponse(match));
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

        public void Add(Expense item) => _expenses.Add(item);

        public Task SavePostAsync(
            Expense item,
            FinancialMovement movement,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task SaveReversalAsync(
            Expense original,
            Expense reversal,
            FinancialMovement movement,
            CancellationToken cancellationToken = default)
        {
            SavedReversals.Add((original, reversal, movement));
            _expenses.Add(reversal);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        private static ExpenseResponse ToResponse(Expense item) =>
            new(
                item.Id,
                item.ExpenseNumber,
                item.SupplierPartyId,
                null,
                item.ProjectId,
                null,
                null,
                item.ExpenseDate,
                item.Description,
                item.Amount,
                item.Currency,
                item.Status,
                item.SourceType,
                item.SourceDocumentId,
                item.ReversalOfExpenseId,
                item.CreatedAtUtc,
                item.UpdatedAtUtc,
                item.PostedAtUtc,
                item.ReversedAtUtc);
    }

    private sealed class FakePaymentRepository(decimal postedPaymentAmount) : ISupplierPaymentRepository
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
            Task.FromResult(postedPaymentAmount);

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

    private sealed class UnusedPartyRepository : IPartyRepository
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
            throw new NotSupportedException();

        public void Add(Party party) => throw new NotSupportedException();

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class UnusedProjectRepository : IProjectRepository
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
            throw new NotSupportedException();

        public Task<bool> CodeExistsAsync(
            string code,
            Guid? excludedProjectId = null,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public void Add(Project project) => throw new NotSupportedException();

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
