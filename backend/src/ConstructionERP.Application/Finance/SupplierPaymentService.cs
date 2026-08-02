using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Finance;

namespace ConstructionERP.Application.Finance;

/// <summary>
/// Supplier payment use cases: draft write, post with overpayment protection, reverse.
/// </summary>
/// <remarks>
/// A payment settles exactly one payable source — a posted expense, or a posted supplier
/// opening payable (ADR-010). Both paths share the lifecycle, the overpayment rule and the
/// settlement movement; they differ only in which record the outstanding amount is measured
/// against and which row is locked when posting.
/// </remarks>
public sealed class SupplierPaymentService(
    ISupplierPaymentRepository payments,
    IExpenseRepository expenses,
    IFinancialOpeningEntryRepository openingEntries,
    IFinancialAccountRepository accounts,
    TimeProvider timeProvider)
{
    public Task<PagedResult<SupplierPaymentResponse>> SearchAsync(
        SupplierPaymentListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return payments.SearchAsync(
            new SupplierPaymentSearchCriteria(
                query.Search,
                query.ExpenseId,
                query.SupplierPartyId,
                query.FinancialAccountId,
                query.Status,
                query.FromDate,
                query.ToDate,
                Pagination.From(query.Page, query.PageSize),
                query.SupplierOpeningEntryId),
            cancellationToken);
    }

    public async Task<OperationResult<SupplierPaymentResponse>> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var payment = await payments.FindResponseAsync(id, cancellationToken);

        return payment is null
            ? OperationResult.Failure<SupplierPaymentResponse>(NotFound(id))
            : OperationResult.Success(payment);
    }

    public async Task<OperationResult<ExpenseSettlementSummary>> GetSettlementSummaryAsync(
        Guid expenseId,
        CancellationToken cancellationToken = default)
    {
        var summary = await payments.GetSettlementSummaryAsync(expenseId, cancellationToken);

        return summary is null
            ? OperationResult.Failure<ExpenseSettlementSummary>(
                OperationError.NotFound($"No expense exists with identifier {expenseId}."))
            : OperationResult.Success(summary);
    }

    public async Task<OperationResult<SupplierPaymentResponse>> CreateAsync(
        SupplierPaymentWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var error = await ValidateTargetAsync(request, excludingPaymentId: null, cancellationToken);

        if (error is not null)
        {
            return OperationResult.Failure<SupplierPaymentResponse>(error);
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        var id = Guid.CreateVersion7();
        var paymentNumber = SupplierPayment.GeneratePaymentNumber(utcNow, id);

        if (await payments.PaymentNumberExistsAsync(paymentNumber, cancellationToken))
        {
            return OperationResult.Failure<SupplierPaymentResponse>(OperationError.Conflict(
                "Duplicate payment number.",
                $"The generated payment number '{paymentNumber}' is already in use."));
        }

        payments.Add(SupplierPayment.CreateDraft(id, DetailsOf(request), paymentNumber, utcNow));
        await payments.SaveChangesAsync(cancellationToken);

        return OperationResult.Success((await payments.FindResponseAsync(id, cancellationToken))!);
    }

    public async Task<OperationResult<SupplierPaymentResponse>> UpdateAsync(
        Guid id,
        SupplierPaymentWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var payment = await payments.FindAsync(id, cancellationToken);

        if (payment is null)
        {
            return OperationResult.Failure<SupplierPaymentResponse>(NotFound(id));
        }

        if (payment.Status != PaymentStatus.Draft)
        {
            return OperationResult.Failure<SupplierPaymentResponse>(OperationError.Conflict(
                "Payment is not a draft.",
                "Only a draft payment can be modified."));
        }

        var error = await ValidateTargetAsync(request, excludingPaymentId: id, cancellationToken);

        if (error is not null)
        {
            return OperationResult.Failure<SupplierPaymentResponse>(error);
        }

        payment.Update(DetailsOf(request), timeProvider.GetUtcNow().UtcDateTime);
        await payments.SaveChangesAsync(cancellationToken);

        return OperationResult.Success((await payments.FindResponseAsync(id, cancellationToken))!);
    }

    public async Task<OperationResult<SupplierPaymentResponse>> PostAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var payment = await payments.FindAsync(id, cancellationToken);

        if (payment is null)
        {
            return OperationResult.Failure<SupplierPaymentResponse>(NotFound(id));
        }

        if (payment.Status != PaymentStatus.Draft)
        {
            return OperationResult.Failure<SupplierPaymentResponse>(OperationError.Conflict(
                "Payment cannot be posted.",
                "Only a draft payment can be posted."));
        }

        var request = ToRequest(payment);

        // Re-checked here because posting is what creates the financial effect. The same rule
        // runs again inside SavePostAsync under FOR UPDATE; this catches the common case before
        // the payment entity is mutated.
        var error = await ValidateTargetAsync(request, excludingPaymentId: payment.Id, cancellationToken);

        if (error is not null)
        {
            return OperationResult.Failure<SupplierPaymentResponse>(error);
        }

        var account = await accounts.FindAsync(payment.FinancialAccountId, cancellationToken);

        if (account is null || !account.IsAssignable)
        {
            return OperationResult.Failure<SupplierPaymentResponse>(OperationError.Conflict(
                "Financial account unavailable.",
                "The selected financial account is archived or no longer exists."));
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        payment.Post(utcNow);

        FinancialMovement movement;

        if (payment.SupplierOpeningEntryId is { } openingEntryId)
        {
            var openingEntry = await openingEntries.FindAsync(openingEntryId, cancellationToken);

            if (openingEntry is null)
            {
                return OperationResult.Failure<SupplierPaymentResponse>(OperationError.Invalid(
                    "supplierOpeningEntryId", "The selected opening entry does not exist."));
            }

            movement = FinancialMovement.ForPostedPaymentAgainstOpening(
                payment, openingEntry, utcNow);
        }
        else
        {
            var expense = await expenses.FindAsync(payment.ExpenseId!.Value, cancellationToken);

            if (expense is null)
            {
                return OperationResult.Failure<SupplierPaymentResponse>(
                    OperationError.Invalid("expenseId", "The selected expense does not exist."));
            }

            movement = FinancialMovement.ForPostedPayment(payment, expense, utcNow);
        }

        try
        {
            await payments.SavePostAsync(payment, movement, cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            return OperationResult.Failure<SupplierPaymentResponse>(OperationError.Conflict(
                "Payment cannot be posted.",
                ex.Message));
        }

        return OperationResult.Success((await payments.FindResponseAsync(id, cancellationToken))!);
    }

    public async Task<OperationResult<SupplierPaymentResponse>> ReverseAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var payment = await payments.FindAsync(id, cancellationToken);

        if (payment is null)
        {
            return OperationResult.Failure<SupplierPaymentResponse>(NotFound(id));
        }

        if (payment.Status == PaymentStatus.Draft)
        {
            return OperationResult.Failure<SupplierPaymentResponse>(OperationError.Conflict(
                "Payment cannot be reversed.",
                "A draft payment cannot be reversed."));
        }

        if (payment.Status == PaymentStatus.Reversed || payment.ReversalOfPaymentId is not null)
        {
            return OperationResult.Failure<SupplierPaymentResponse>(OperationError.Conflict(
                "Already reversed.",
                "This payment has already been reversed."));
        }

        if (payment.Status != PaymentStatus.Posted)
        {
            return OperationResult.Failure<SupplierPaymentResponse>(OperationError.Conflict(
                "Payment cannot be reversed.",
                "Only a posted payment can be reversed."));
        }

        Expense? expense = null;
        FinancialOpeningEntry? openingEntry = null;

        if (payment.SupplierOpeningEntryId is { } openingEntryId)
        {
            openingEntry = await openingEntries.FindAsync(openingEntryId, cancellationToken);

            if (openingEntry is null)
            {
                return OperationResult.Failure<SupplierPaymentResponse>(OperationError.NotFound(
                    $"No opening entry exists with identifier {openingEntryId}."));
            }
        }
        else
        {
            expense = await expenses.FindAsync(payment.ExpenseId!.Value, cancellationToken);

            if (expense is null)
            {
                return OperationResult.Failure<SupplierPaymentResponse>(OperationError.NotFound(
                    $"No expense exists with identifier {payment.ExpenseId}."));
            }
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        payment.MarkReversed(utcNow);

        var reversalId = Guid.CreateVersion7();
        var reversalNumber = SupplierPayment.GeneratePaymentNumber(utcNow, reversalId);

        if (await payments.PaymentNumberExistsAsync(reversalNumber, cancellationToken))
        {
            return OperationResult.Failure<SupplierPaymentResponse>(OperationError.Conflict(
                "Duplicate payment number.",
                $"The generated payment number '{reversalNumber}' is already in use."));
        }

        var reversal = SupplierPayment.CreateReversal(reversalId, payment, reversalNumber, utcNow);

        var movement = openingEntry is null
            ? FinancialMovement.ForReversedPayment(payment, reversal, expense!, utcNow)
            : FinancialMovement.ForReversedPaymentAgainstOpening(
                payment, reversal, openingEntry, utcNow);

        try
        {
            await payments.SaveReversalAsync(payment, reversal, movement, cancellationToken);
        }
        catch (InvalidOperationException exception)
        {
            // The repository re-checked the lifecycle and the target under row locks and
            // refused. A loser of that race gets the same 409 the checks above return.
            return OperationResult.Failure<SupplierPaymentResponse>(OperationError.Conflict(
                "Payment cannot be reversed.",
                exception.Message));
        }

        return OperationResult.Success((await payments.FindResponseAsync(id, cancellationToken))!);
    }

    /// <summary>
    /// Validates the payable source, the supplier, the account, the currencies and the
    /// outstanding amount, for whichever of the two targets the request names.
    /// </summary>
    private async Task<OperationError?> ValidateTargetAsync(
        SupplierPaymentWriteRequest request,
        Guid? excludingPaymentId,
        CancellationToken cancellationToken)
    {
        if (request.ExpenseId is not null == (request.SupplierOpeningEntryId is not null))
        {
            return OperationError.Invalid(
                "expenseId",
                "Supply exactly one target: either expenseId or supplierOpeningEntryId.");
        }

        var accountError = await ValidateAccountAsync(request, cancellationToken);

        if (accountError is not null)
        {
            return accountError;
        }

        return request.SupplierOpeningEntryId is { } openingEntryId
            ? await ValidateOpeningTargetAsync(
                request, openingEntryId, excludingPaymentId, cancellationToken)
            : await ValidateExpenseTargetAsync(
                request, request.ExpenseId!.Value, excludingPaymentId, cancellationToken);
    }

    private async Task<OperationError?> ValidateAccountAsync(
        SupplierPaymentWriteRequest request,
        CancellationToken cancellationToken)
    {
        var account = await accounts.FindAsync(request.FinancialAccountId!.Value, cancellationToken);

        if (account is null)
        {
            return OperationError.Invalid(
                "financialAccountId", "The selected financial account does not exist.");
        }

        if (!account.IsAssignable)
        {
            return OperationError.Invalid(
                "financialAccountId",
                "The selected financial account is archived and cannot be used for a payment.");
        }

        return string.Equals(account.Currency, request.Currency, StringComparison.OrdinalIgnoreCase)
            ? null
            : OperationError.Invalid(
                "currency", "The payment currency must match the financial account currency.");
    }

    private async Task<OperationError?> ValidateExpenseTargetAsync(
        SupplierPaymentWriteRequest request,
        Guid expenseId,
        Guid? excludingPaymentId,
        CancellationToken cancellationToken)
    {
        var expense = await expenses.FindAsync(expenseId, cancellationToken);

        if (expense is null)
        {
            return OperationError.Invalid("expenseId", "The selected expense does not exist.");
        }

        if (expense.Status != ExpenseStatus.Posted || expense.ReversalOfExpenseId is not null)
        {
            return OperationError.Invalid(
                "expenseId", "Only a posted, non-reversed expense can be paid.");
        }

        if (expense.SupplierPartyId != request.SupplierPartyId)
        {
            return OperationError.Invalid(
                "supplierPartyId", "The supplier must match the expense supplier.");
        }

        if (!string.Equals(expense.Currency, request.Currency, StringComparison.OrdinalIgnoreCase))
        {
            return OperationError.Invalid(
                "currency", "The payment currency must match the expense currency.");
        }

        var alreadyPosted = await payments.SumPostedPaymentAmountAsync(
            expenseId, excludingPaymentId, cancellationToken);
        var remaining = expense.Amount - alreadyPosted;

        return request.Amount!.Value > remaining
            ? OperationError.Conflict(
                "Payment would overpay the expense.",
                $"The remaining amount on this expense is {remaining} {expense.Currency}.")
            : null;
    }

    private async Task<OperationError?> ValidateOpeningTargetAsync(
        SupplierPaymentWriteRequest request,
        Guid openingEntryId,
        Guid? excludingPaymentId,
        CancellationToken cancellationToken)
    {
        var entry = await openingEntries.FindAsync(openingEntryId, cancellationToken);

        if (entry is null)
        {
            return OperationError.Invalid(
                "supplierOpeningEntryId", "The selected opening entry does not exist.");
        }

        if (entry.Type != FinancialOpeningEntryType.SupplierPayable)
        {
            return OperationError.Invalid(
                "supplierOpeningEntryId",
                "Only a supplier payable opening entry can be settled by a payment.");
        }

        if (!entry.IsActivePostedOpening)
        {
            return OperationError.Invalid(
                "supplierOpeningEntryId",
                "Only a posted, non-reversed opening entry can be paid.");
        }

        if (entry.PartyId != request.SupplierPartyId)
        {
            return OperationError.Invalid(
                "supplierPartyId", "The supplier must match the opening entry party.");
        }

        if (!string.Equals(entry.Currency, request.Currency, StringComparison.OrdinalIgnoreCase))
        {
            return OperationError.Invalid(
                "currency", "The payment currency must match the opening entry currency.");
        }

        var alreadyPosted = await openingEntries.SumPostedSettlementAmountAsync(
            openingEntryId, excludingPaymentId, cancellationToken);
        var remaining = entry.Amount - alreadyPosted;

        return request.Amount!.Value > remaining
            ? OperationError.Conflict(
                "Payment would overpay the opening payable.",
                $"The remaining amount on this opening entry is {remaining} {entry.Currency}.")
            : null;
    }

    private static SupplierPaymentDetails DetailsOf(SupplierPaymentWriteRequest request) =>
        new(
            request.ExpenseId,
            request.SupplierOpeningEntryId,
            request.SupplierPartyId!.Value,
            request.FinancialAccountId!.Value,
            request.PaymentDate!.Value,
            request.Description,
            request.Amount!.Value,
            request.Currency);

    private static SupplierPaymentWriteRequest ToRequest(SupplierPayment payment) =>
        new(
            payment.ExpenseId,
            payment.SupplierPartyId,
            payment.FinancialAccountId,
            payment.PaymentDate,
            payment.Description,
            payment.Amount,
            payment.Currency,
            payment.SupplierOpeningEntryId);

    private static OperationError NotFound(Guid id) =>
        OperationError.NotFound($"No payment exists with identifier {id}.");
}
