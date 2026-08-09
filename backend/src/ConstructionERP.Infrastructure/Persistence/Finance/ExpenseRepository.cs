using ConstructionERP.Application.Common;
using ConstructionERP.Application.Finance;
using ConstructionERP.Domain.Finance;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ConstructionERP.Infrastructure.Persistence.Finance;

/// <summary>
/// Entity Framework Core persistence for expenses and their financial movements.
/// </summary>
/// <remarks>
/// <para>
/// Concurrency strategy for reversal: inside one transaction the expense row is locked with
/// PostgreSQL <c>SELECT … FOR UPDATE</c>, reloaded, and both its lifecycle and its active
/// posted payments are re-checked under that lock before the counter-record and the opposite
/// movement are written. The service's pre-checks run against an unlocked snapshot and are a
/// fast path only; this is what actually decides (ADR-008).
/// </para>
/// <para>
/// The same <c>Expenses</c> row is the lock supplier-payment posting takes, so an expense
/// cannot be reversed while a payment against it is posting, and vice versa. Lock order across
/// the supplier-finance module is always target-then-settlement, so these paths cannot deadlock.
/// </para>
/// <para>
/// <c>IX_Expenses_ReversalOfExpenseId</c> is the final barrier: even if two reversals somehow
/// got past the checks, only one counter-record can exist per original.
/// </para>
/// </remarks>
internal sealed class ExpenseRepository(ConstructionErpDbContext dbContext) : IExpenseRepository
{
    public async Task<PagedResult<ExpenseResponse>> SearchAsync(
        ExpenseSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = dbContext.Expenses.AsNoTracking()
            .Where(expense => expense.SourceType == ExpenseSourceType.Manual);

        if (criteria.SupplierPartyId is { } supplierPartyId)
        {
            query = query.Where(expense => expense.SupplierPartyId == supplierPartyId);
        }

        if (criteria.ProjectId is { } projectId)
        {
            query = query.Where(expense => expense.ProjectId == projectId);
        }

        if (criteria.Status is { } status)
        {
            query = query.Where(expense => expense.Status == status);
        }

        if (criteria.FromDate is { } fromDate)
        {
            query = query.Where(expense => expense.ExpenseDate >= fromDate);
        }

        if (criteria.ToDate is { } toDate)
        {
            query = query.Where(expense => expense.ExpenseDate <= toDate);
        }

        if (!string.IsNullOrWhiteSpace(criteria.Search))
        {
            var pattern = $"%{Like.Escape(criteria.Search.Trim())}%";

            query = query.Where(expense =>
                EF.Functions.ILike(expense.ExpenseNumber, pattern, Like.EscapeCharacter)
                || EF.Functions.ILike(expense.Description, pattern, Like.EscapeCharacter));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await ToResponses(
                query
                    .OrderByDescending(expense => expense.ExpenseDate)
                    .ThenByDescending(expense => expense.CreatedAtUtc))
            .Skip(criteria.Pagination.Skip)
            .Take(criteria.Pagination.PageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<ExpenseResponse>(
            items,
            criteria.Pagination.Page,
            criteria.Pagination.PageSize,
            totalCount);
    }

    public async Task<ExpenseResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        await ToResponses(dbContext.Expenses.AsNoTracking().Where(expense => expense.Id == id))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<Expense?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        dbContext.Expenses.FirstOrDefaultAsync(expense => expense.Id == id, cancellationToken);

    public Task<bool> ExpenseNumberExistsAsync(
        string expenseNumber,
        CancellationToken cancellationToken = default) =>
        dbContext.Expenses.AnyAsync(
            expense => expense.ExpenseNumber == expenseNumber,
            cancellationToken);

    public Task<int> CountMovementsForExpenseAsync(
        Guid expenseId,
        CancellationToken cancellationToken = default) =>
        dbContext.FinancialMovements.CountAsync(
            movement => movement.ExpenseId == expenseId,
            cancellationToken);

    public void Add(Expense expense) => dbContext.Expenses.Add(expense);

    public async Task SavePostAsync(
        Expense expense,
        FinancialMovement movement,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(expense);
        ArgumentNullException.ThrowIfNull(movement);

        await using var transaction =
            await dbContext.Database.BeginTransactionAsync(cancellationToken);

        dbContext.FinancialMovements.Add(movement);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task SaveReversalAsync(
        Expense original,
        Expense reversal,
        FinancialMovement movement,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(reversal);
        ArgumentNullException.ThrowIfNull(movement);

        await using var transaction =
            await dbContext.Database.BeginTransactionAsync(cancellationToken);

        // The row a concurrent payment post also locks, so the payment re-check below cannot
        // race a settlement that commits between the service's check and this transaction.
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "Expenses" WHERE "Id" = {original.Id} FOR UPDATE""",
            cancellationToken);

        // The in-memory status change made by the service is discarded and re-decided from the
        // locked row, so two concurrent reversals cannot both create a counter-record.
        await dbContext.Entry(original).ReloadAsync(cancellationToken);

        if (original.Status != ExpenseStatus.Posted || original.ReversalOfExpenseId is not null)
        {
            throw new InvalidOperationException(
                "Only a posted, non-reversed expense can be reversed.");
        }

        if (await HasActivePostedPaymentsAsync(original.Id, cancellationToken))
        {
            throw new InvalidOperationException(
                "This expense has posted supplier payments. Reverse those payments before "
                + "reversing the expense. Draft payments do not block reversal.");
        }

        original.MarkReversed(reversal.CreatedAtUtc);

        dbContext.Expenses.Add(reversal);
        dbContext.FinancialMovements.Add(movement);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
            })
        {
            // IX_Expenses_ReversalOfExpenseId caught a race the checks above could not see. The
            // caller gets a business explanation, never the constraint name.
            throw new InvalidOperationException(
                "This expense has already been reversed. Reload and try again.",
                exception);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Whether any posted, non-reversal supplier payment still settles this expense. Mirrors
    /// <c>SumPostedPaymentAmountAsync</c>'s filter; drafts and reversal counter-records never count.
    /// </summary>
    private Task<bool> HasActivePostedPaymentsAsync(
        Guid expenseId,
        CancellationToken cancellationToken) =>
        dbContext.SupplierPayments.AsNoTracking().AnyAsync(
            payment => payment.ExpenseId == expenseId
                && payment.Status == PaymentStatus.Posted
                && payment.ReversalOfPaymentId == null,
            cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);

    private IQueryable<ExpenseResponse> ToResponses(IQueryable<Expense> query) =>
        query.Select(expense => new ExpenseResponse(
            expense.Id,
            expense.ExpenseNumber,
            expense.SupplierPartyId,
            dbContext.Parties
                .Where(party => party.Id == expense.SupplierPartyId)
                .Select(party => party.DisplayName)
                .FirstOrDefault(),
            expense.ProjectId,
            expense.ProjectId == null
                ? null
                : dbContext.Projects
                    .Where(project => project.Id == expense.ProjectId)
                    .Select(project => project.Code)
                    .FirstOrDefault(),
            expense.ProjectId == null
                ? null
                : dbContext.Projects
                    .Where(project => project.Id == expense.ProjectId)
                    .Select(project => project.Name)
                    .FirstOrDefault(),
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
            expense.ReversedAtUtc));
}
