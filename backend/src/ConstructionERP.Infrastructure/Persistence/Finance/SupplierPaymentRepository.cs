using ConstructionERP.Application.Common;
using ConstructionERP.Application.Finance;
using ConstructionERP.Domain.Finance;
using Microsoft.EntityFrameworkCore;

namespace ConstructionERP.Infrastructure.Persistence.Finance;

/// <summary>
/// EF Core persistence for supplier payments.
/// </summary>
/// <remarks>
/// <para>
/// Concurrency strategy for posting: inside one database transaction the payment's target row —
/// the expense, or the supplier opening entry — is locked with PostgreSQL
/// <c>SELECT … FOR UPDATE</c>, remaining liability is recomputed from posted non-reversal
/// payments, and only then are the payment status change and settlement movement written.
/// Concurrent posters serialize on that lock and the second overpay fails.
/// </para>
/// <para>
/// Opening-entry reversal locks the same <c>FinancialOpeningEntries</c> row, so a settlement
/// cannot post while the opening it settles is being reversed.
/// </para>
/// </remarks>
internal sealed class SupplierPaymentRepository(ConstructionErpDbContext dbContext)
    : ISupplierPaymentRepository
{
    public async Task<PagedResult<SupplierPaymentResponse>> SearchAsync(
        SupplierPaymentSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = dbContext.SupplierPayments.AsNoTracking();

        if (criteria.ExpenseId is { } expenseId)
        {
            query = query.Where(payment => payment.ExpenseId == expenseId);
        }

        if (criteria.SupplierOpeningEntryId is { } openingEntryId)
        {
            query = query.Where(payment => payment.SupplierOpeningEntryId == openingEntryId);
        }

        if (criteria.SupplierPartyId is { } supplierPartyId)
        {
            query = query.Where(payment => payment.SupplierPartyId == supplierPartyId);
        }

        if (criteria.FinancialAccountId is { } accountId)
        {
            query = query.Where(payment => payment.FinancialAccountId == accountId);
        }

        if (criteria.Status is { } status)
        {
            query = query.Where(payment => payment.Status == status);
        }

        if (criteria.FromDate is { } fromDate)
        {
            query = query.Where(payment => payment.PaymentDate >= fromDate);
        }

        if (criteria.ToDate is { } toDate)
        {
            query = query.Where(payment => payment.PaymentDate <= toDate);
        }

        if (!string.IsNullOrWhiteSpace(criteria.Search))
        {
            var pattern = $"%{Like.Escape(criteria.Search.Trim())}%";

            query = query.Where(payment =>
                EF.Functions.ILike(payment.PaymentNumber, pattern, Like.EscapeCharacter)
                || (payment.Description != null
                    && EF.Functions.ILike(payment.Description, pattern, Like.EscapeCharacter)));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await ToResponses(
                query
                    .OrderByDescending(payment => payment.PaymentDate)
                    .ThenByDescending(payment => payment.CreatedAtUtc))
            .Skip(criteria.Pagination.Skip)
            .Take(criteria.Pagination.PageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<SupplierPaymentResponse>(
            items,
            criteria.Pagination.Page,
            criteria.Pagination.PageSize,
            totalCount);
    }

    public async Task<SupplierPaymentResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        await ToResponses(dbContext.SupplierPayments.AsNoTracking().Where(payment => payment.Id == id))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<SupplierPayment?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        dbContext.SupplierPayments.FirstOrDefaultAsync(payment => payment.Id == id, cancellationToken);

    public Task<bool> PaymentNumberExistsAsync(
        string paymentNumber,
        CancellationToken cancellationToken = default) =>
        dbContext.SupplierPayments.AnyAsync(
            payment => payment.PaymentNumber == paymentNumber,
            cancellationToken);

    public async Task<decimal> SumPostedPaymentAmountAsync(
        Guid expenseId,
        Guid? excludingPaymentId = null,
        CancellationToken cancellationToken = default)
    {
        var query = dbContext.SupplierPayments.AsNoTracking()
            .Where(payment =>
                payment.ExpenseId == expenseId
                && payment.Status == PaymentStatus.Posted
                && payment.ReversalOfPaymentId == null);

        if (excludingPaymentId is { } excluded)
        {
            query = query.Where(payment => payment.Id != excluded);
        }

        return await query.SumAsync(payment => payment.Amount, cancellationToken);
    }

    public async Task<ExpenseSettlementSummary?> GetSettlementSummaryAsync(
        Guid expenseId,
        CancellationToken cancellationToken = default)
    {
        var expense = await dbContext.Expenses
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == expenseId, cancellationToken);

        if (expense is null)
        {
            return null;
        }

        var postedPaymentAmount = await SumPostedPaymentAmountAsync(expenseId, null, cancellationToken);
        var remaining = expense.Amount - postedPaymentAmount;

        return new ExpenseSettlementSummary(
            expense.Id,
            expense.Amount,
            postedPaymentAmount,
            remaining < 0m ? 0m : remaining,
            remaining <= 0m && expense.Status == ExpenseStatus.Posted,
            expense.Currency);
    }

    public void Add(SupplierPayment payment) => dbContext.SupplierPayments.Add(payment);

    public async Task SavePostAsync(
        SupplierPayment payment,
        FinancialMovement movement,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payment);
        ArgumentNullException.ThrowIfNull(movement);

        await using var transaction =
            await dbContext.Database.BeginTransactionAsync(cancellationToken);

        if (payment.SupplierOpeningEntryId is { } openingEntryId)
        {
            await LockOpeningEntryAndCheckRemainingAsync(payment, openingEntryId, cancellationToken);
        }
        else
        {
            await LockExpenseAndCheckRemainingAsync(
                payment, payment.ExpenseId!.Value, cancellationToken);
        }

        dbContext.FinancialMovements.Add(movement);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task LockExpenseAndCheckRemainingAsync(
        SupplierPayment payment,
        Guid expenseId,
        CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "Expenses" WHERE "Id" = {expenseId} FOR UPDATE""",
            cancellationToken);

        var expense = await dbContext.Expenses
            .AsNoTracking()
            .FirstAsync(item => item.Id == expenseId, cancellationToken);

        if (expense.Status != ExpenseStatus.Posted || expense.ReversalOfExpenseId is not null)
        {
            throw new InvalidOperationException(
                "Only a posted, non-reversed expense can be paid.");
        }

        var alreadyPosted = await SumPostedPaymentAmountAsync(
            expenseId,
            excludingPaymentId: payment.Id,
            cancellationToken);

        var remaining = expense.Amount - alreadyPosted;

        if (payment.Amount > remaining)
        {
            throw new InvalidOperationException(
                $"Payment would overpay the expense. Remaining amount is {remaining} {expense.Currency}.");
        }
    }

    private async Task LockOpeningEntryAndCheckRemainingAsync(
        SupplierPayment payment,
        Guid openingEntryId,
        CancellationToken cancellationToken)
    {
        // The same row the opening-entry reversal locks, so posting a settlement and reversing
        // the opening it settles can never interleave.
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "FinancialOpeningEntries" WHERE "Id" = {openingEntryId} FOR UPDATE""",
            cancellationToken);

        var entry = await dbContext.FinancialOpeningEntries
            .AsNoTracking()
            .FirstAsync(item => item.Id == openingEntryId, cancellationToken);

        if (entry.Type != FinancialOpeningEntryType.SupplierPayable || !entry.IsActivePostedOpening)
        {
            throw new InvalidOperationException(
                "Only an active posted supplier opening payable can be paid.");
        }

        var alreadyPosted = await SumPostedOpeningPaymentAmountAsync(
            openingEntryId, payment.Id, cancellationToken);

        var remaining = entry.Amount - alreadyPosted;

        if (payment.Amount > remaining)
        {
            throw new InvalidOperationException(
                "Payment would overpay the opening payable. "
                + $"Remaining amount is {remaining} {entry.Currency}.");
        }
    }

    private async Task<decimal> SumPostedOpeningPaymentAmountAsync(
        Guid openingEntryId,
        Guid? excludingPaymentId,
        CancellationToken cancellationToken)
    {
        var query = dbContext.SupplierPayments.AsNoTracking()
            .Where(payment =>
                payment.SupplierOpeningEntryId == openingEntryId
                && payment.Status == PaymentStatus.Posted
                && payment.ReversalOfPaymentId == null);

        if (excludingPaymentId is { } excluded)
        {
            query = query.Where(payment => payment.Id != excluded);
        }

        return await query.SumAsync(payment => payment.Amount, cancellationToken);
    }

    public async Task SaveReversalAsync(
        SupplierPayment original,
        SupplierPayment reversal,
        FinancialMovement movement,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(reversal);
        ArgumentNullException.ThrowIfNull(movement);

        await using var transaction =
            await dbContext.Database.BeginTransactionAsync(cancellationToken);

        // Reversing a payment restores the opening payable, so it must serialize against both a
        // concurrent settlement post and a concurrent reversal of the opening itself. Expense
        // payments keep their established behaviour and lock nothing extra here.
        if (original.SupplierOpeningEntryId is { } openingEntryId)
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""SELECT 1 FROM "FinancialOpeningEntries" WHERE "Id" = {openingEntryId} FOR UPDATE""",
                cancellationToken);
        }

        dbContext.SupplierPayments.Add(reversal);
        dbContext.FinancialMovements.Add(movement);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);

    private IQueryable<SupplierPaymentResponse> ToResponses(IQueryable<SupplierPayment> query) =>
        query.Select(payment => new SupplierPaymentResponse(
            payment.Id,
            payment.PaymentNumber,
            payment.ExpenseId,
            dbContext.Expenses
                .Where(expense => expense.Id == payment.ExpenseId)
                .Select(expense => expense.ExpenseNumber)
                .FirstOrDefault(),
            payment.SupplierPartyId,
            dbContext.Parties
                .Where(party => party.Id == payment.SupplierPartyId)
                .Select(party => party.DisplayName)
                .FirstOrDefault(),
            payment.FinancialAccountId,
            dbContext.FinancialAccounts
                .Where(account => account.Id == payment.FinancialAccountId)
                .Select(account => account.Code)
                .FirstOrDefault(),
            payment.PaymentDate,
            payment.Description,
            payment.Amount,
            payment.Currency,
            payment.Status,
            payment.ReversalOfPaymentId,
            payment.CreatedAtUtc,
            payment.UpdatedAtUtc,
            payment.PostedAtUtc,
            payment.ReversedAtUtc,
            payment.SupplierOpeningEntryId,
            dbContext.FinancialOpeningEntries
                .Where(entry => entry.Id == payment.SupplierOpeningEntryId)
                .Select(entry => entry.OpeningNumber)
                .FirstOrDefault()));
}
