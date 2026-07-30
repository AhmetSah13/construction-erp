using ConstructionERP.Application.Common;
using ConstructionERP.Application.Finance;
using ConstructionERP.Domain.Finance;
using Microsoft.EntityFrameworkCore;

namespace ConstructionERP.Infrastructure.Persistence.Finance;

/// <summary>
/// Entity Framework Core persistence for expenses and their financial movements.
/// </summary>
internal sealed class ExpenseRepository(ConstructionErpDbContext dbContext) : IExpenseRepository
{
    public async Task<PagedResult<ExpenseResponse>> SearchAsync(
        ExpenseSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = dbContext.Expenses.AsNoTracking();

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

        dbContext.Expenses.Add(reversal);
        dbContext.FinancialMovements.Add(movement);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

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
            expense.ReversalOfExpenseId,
            expense.CreatedAtUtc,
            expense.UpdatedAtUtc,
            expense.PostedAtUtc,
            expense.ReversedAtUtc));
}
