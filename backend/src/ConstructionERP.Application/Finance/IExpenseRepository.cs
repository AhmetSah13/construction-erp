using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Finance;

namespace ConstructionERP.Application.Finance;

/// <summary>
/// Persistence for expenses and the movements they produce.
/// </summary>
/// <remarks>
/// Posting and reversal each write more than one row and must be atomic (CLAUDE.md rule 18).
/// Those paths go through dedicated methods that open a single database transaction rather
/// than through a generic unit of work.
/// </remarks>
public interface IExpenseRepository
{
    Task<PagedResult<ExpenseResponse>> SearchAsync(
        ExpenseSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<ExpenseResponse?> FindResponseAsync(Guid id, CancellationToken cancellationToken = default);

    Task<Expense?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    Task<bool> ExpenseNumberExistsAsync(
        string expenseNumber,
        CancellationToken cancellationToken = default);

    Task<int> CountMovementsForExpenseAsync(
        Guid expenseId,
        CancellationToken cancellationToken = default);

    void Add(Expense expense);

    /// <summary>
    /// Persists a posted expense and its liability movement in one transaction.
    /// </summary>
    Task SavePostAsync(
        Expense expense,
        FinancialMovement movement,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists the reversed original, the counter-record and the opposite movement in one
    /// transaction.
    /// </summary>
    Task SaveReversalAsync(
        Expense original,
        Expense reversal,
        FinancialMovement movement,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

public sealed record ExpenseSearchCriteria(
    string? Search,
    Guid? SupplierPartyId,
    Guid? ProjectId,
    ExpenseStatus? Status,
    DateOnly? FromDate,
    DateOnly? ToDate,
    Pagination Pagination);
