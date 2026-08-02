using ConstructionERP.Application.Common;
using ConstructionERP.Application.Finance;
using ConstructionERP.Domain.Finance;
using Microsoft.EntityFrameworkCore;
using Npgsql;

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
/// Reversal locks the same target row and then the payment row, reloads the payment and
/// re-decides its lifecycle under those locks, so two concurrent reversals cannot both restore
/// the money. Locks are always taken target-then-settlement across this module, so payment
/// reversal, payment posting, expense reversal and opening reversal cannot deadlock.
/// </para>
/// <para>
/// Opening-entry reversal locks the same <c>FinancialOpeningEntries</c> row, so a settlement
/// cannot post while the opening it settles is being reversed.
/// </para>
/// <para>
/// <c>IX_SupplierPayments_ReversalOfPaymentId</c> is the final barrier: at most one
/// counter-record may point at any payment, whatever the application checks concluded.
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
        var supplierReturnCreditAmount = await SumSupplierReturnCreditAsync(expenseId, cancellationToken);
        var remaining = expense.Amount - postedPaymentAmount - supplierReturnCreditAmount;

        return new ExpenseSettlementSummary(
            expense.Id,
            expense.Amount,
            postedPaymentAmount,
            supplierReturnCreditAmount,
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

        // A posted supplier return credits part of this payable. Ignoring it here would let a
        // payment drive the derived position below zero, which no reversal could explain.
        var remaining = expense.Amount
                        - alreadyPosted
                        - await SumSupplierReturnCreditAsync(expenseId, cancellationToken);

        if (payment.Amount > remaining)
        {
            throw new InvalidOperationException(
                $"Payment would overpay the expense. Remaining amount is {remaining} {expense.Currency}.");
        }
    }

    /// <summary>
    /// Net supplier-return credit against the expense: posted credits less any that a return
    /// reversal has restored.
    /// </summary>
    private async Task<decimal> SumSupplierReturnCreditAsync(
        Guid expenseId,
        CancellationToken cancellationToken) =>
        -await dbContext.FinancialMovements.AsNoTracking()
            .Where(movement => movement.ExpenseId == expenseId
                               && (movement.Kind == FinancialMovementKind.SupplierReturnCredit
                                   || movement.Kind
                                   == FinancialMovementKind.SupplierReturnCreditReversal))
            .SumAsync(movement => movement.SignedAmount, cancellationToken);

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

        // Target first, then the settlement row. Every supplier-finance path takes the locks in
        // this order — posting locks only the target, expense reversal locks only the expense —
        // so no two of them can deadlock.
        //
        // Reversing a payment restores the payable position, so it must serialize against a
        // concurrent settlement post and against a concurrent reversal of the target itself.
        if (original.SupplierOpeningEntryId is { } openingEntryId)
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""SELECT 1 FROM "FinancialOpeningEntries" WHERE "Id" = {openingEntryId} FOR UPDATE""",
                cancellationToken);
        }
        else
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""SELECT 1 FROM "Expenses" WHERE "Id" = {original.ExpenseId} FOR UPDATE""",
                cancellationToken);
        }

        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "SupplierPayments" WHERE "Id" = {original.Id} FOR UPDATE""",
            cancellationToken);

        // The in-memory status change made by the service is discarded and re-decided from the
        // locked row, so two concurrent reversals cannot both restore the money.
        await dbContext.Entry(original).ReloadAsync(cancellationToken);

        if (original.Status != PaymentStatus.Posted || original.ReversalOfPaymentId is not null)
        {
            throw new InvalidOperationException(
                "Only a posted, non-reversed payment can be reversed.");
        }

        await EnsureTargetStillExistsAsync(original, cancellationToken);

        original.MarkReversed(reversal.CreatedAtUtc);

        dbContext.SupplierPayments.Add(reversal);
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
            // IX_SupplierPayments_ReversalOfPaymentId caught a race the checks above could not
            // see. The caller gets a business explanation, never the constraint name.
            throw new InvalidOperationException(
                "This payment has already been reversed. Reload and try again.",
                exception);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Re-reads the payable source under the lock taken above. The reversal movement restores
    /// this position, so a target that disappeared between the service's read and the lock must
    /// stop the reversal rather than write a movement pointing at nothing.
    /// </summary>
    private async Task EnsureTargetStillExistsAsync(
        SupplierPayment original,
        CancellationToken cancellationToken)
    {
        if (original.SupplierOpeningEntryId is { } openingEntryId)
        {
            var entryExists = await dbContext.FinancialOpeningEntries
                .AsNoTracking()
                .AnyAsync(entry => entry.Id == openingEntryId, cancellationToken);

            if (!entryExists)
            {
                throw new InvalidOperationException(
                    "The opening entry this payment settles no longer exists.");
            }

            return;
        }

        var expenseExists = await dbContext.Expenses
            .AsNoTracking()
            .AnyAsync(expense => expense.Id == original.ExpenseId, cancellationToken);

        if (!expenseExists)
        {
            throw new InvalidOperationException(
                "The expense this payment settles no longer exists.");
        }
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
