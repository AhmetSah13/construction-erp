using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Finance;

namespace ConstructionERP.Application.Finance;

/// <summary>
/// Supplier payment use cases: draft write, post with overpayment protection, reverse.
/// </summary>
public sealed class SupplierPaymentService(
    ISupplierPaymentRepository payments,
    IExpenseRepository expenses,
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
                Pagination.From(query.Page, query.PageSize)),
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

        var context = await ResolveContextAsync(request, cancellationToken);

        if (context.Error is { } error)
        {
            return OperationResult.Failure<SupplierPaymentResponse>(error);
        }

        var overpay = await CheckWouldOverpayAsync(
            context.Expense!.Id,
            request.Amount!.Value,
            excludingPaymentId: null,
            cancellationToken);

        if (overpay is { } overpayError)
        {
            return OperationResult.Failure<SupplierPaymentResponse>(overpayError);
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

        var payment = SupplierPayment.CreateDraft(
            id,
            DetailsOf(request),
            paymentNumber,
            utcNow);

        payments.Add(payment);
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

        var context = await ResolveContextAsync(request, cancellationToken);

        if (context.Error is { } error)
        {
            return OperationResult.Failure<SupplierPaymentResponse>(error);
        }

        var overpay = await CheckWouldOverpayAsync(
            context.Expense!.Id,
            request.Amount!.Value,
            excludingPaymentId: id,
            cancellationToken);

        if (overpay is { } overpayError)
        {
            return OperationResult.Failure<SupplierPaymentResponse>(overpayError);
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

        var expense = await expenses.FindAsync(payment.ExpenseId, cancellationToken);

        if (expense is null)
        {
            return OperationResult.Failure<SupplierPaymentResponse>(
                OperationError.Invalid("expenseId", "The selected expense does not exist."));
        }

        var readiness = EnsureExpensePayable(expense, payment.SupplierPartyId, payment.Currency);

        if (readiness is { } readinessError)
        {
            return OperationResult.Failure<SupplierPaymentResponse>(readinessError);
        }

        var account = await accounts.FindAsync(payment.FinancialAccountId, cancellationToken);

        if (account is null || !account.IsAssignable)
        {
            return OperationResult.Failure<SupplierPaymentResponse>(OperationError.Conflict(
                "Financial account unavailable.",
                "The selected financial account is archived or no longer exists."));
        }

        if (!string.Equals(account.Currency, payment.Currency, StringComparison.Ordinal))
        {
            return OperationResult.Failure<SupplierPaymentResponse>(OperationError.Invalid(
                "financialAccountId",
                "The financial account currency must match the payment currency."));
        }

        // Remaining check also runs inside SavePostAsync under FOR UPDATE; this catches the
        // common case before mutating the payment entity.
        var overpay = await CheckWouldOverpayAsync(
            expense.Id,
            payment.Amount,
            excludingPaymentId: payment.Id,
            cancellationToken);

        if (overpay is { } overpayError)
        {
            return OperationResult.Failure<SupplierPaymentResponse>(overpayError);
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        payment.Post(utcNow);
        var movement = FinancialMovement.ForPostedPayment(payment, expense, utcNow);

        try
        {
            await payments.SavePostAsync(payment, movement, expense.Id, cancellationToken);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("overpay", StringComparison.OrdinalIgnoreCase))
        {
            return OperationResult.Failure<SupplierPaymentResponse>(OperationError.Conflict(
                "Payment would overpay the expense.",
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

        var expense = await expenses.FindAsync(payment.ExpenseId, cancellationToken);

        if (expense is null)
        {
            return OperationResult.Failure<SupplierPaymentResponse>(
                OperationError.NotFound($"No expense exists with identifier {payment.ExpenseId}."));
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
        var movement = FinancialMovement.ForReversedPayment(payment, reversal, expense, utcNow);

        await payments.SaveReversalAsync(payment, reversal, movement, cancellationToken);

        return OperationResult.Success((await payments.FindResponseAsync(id, cancellationToken))!);
    }

    private async Task<(OperationError? Error, Expense? Expense, FinancialAccount? Account)>
        ResolveContextAsync(SupplierPaymentWriteRequest request, CancellationToken cancellationToken)
    {
        var expense = await expenses.FindAsync(request.ExpenseId!.Value, cancellationToken);

        if (expense is null)
        {
            return (
                OperationError.Invalid("expenseId", "The selected expense does not exist."),
                null,
                null);
        }

        var payable = EnsureExpensePayable(expense, request.SupplierPartyId!.Value, request.Currency!);

        if (payable is { } payableError)
        {
            return (payableError, null, null);
        }

        var account = await accounts.FindAsync(request.FinancialAccountId!.Value, cancellationToken);

        if (account is null)
        {
            return (
                OperationError.Invalid(
                    "financialAccountId",
                    "The selected financial account does not exist."),
                null,
                null);
        }

        if (!account.IsAssignable)
        {
            return (
                OperationError.Invalid(
                    "financialAccountId",
                    "The selected financial account is archived and cannot be used for a payment."),
                null,
                null);
        }

        if (!string.Equals(account.Currency, request.Currency, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(expense.Currency, request.Currency, StringComparison.OrdinalIgnoreCase))
        {
            return (
                OperationError.Invalid(
                    "currency",
                    "The payment currency must match both the expense and the financial account."),
                null,
                null);
        }

        return (null, expense, account);
    }

    private static OperationError? EnsureExpensePayable(
        Expense expense,
        Guid supplierPartyId,
        string currency)
    {
        if (expense.Status != ExpenseStatus.Posted || expense.ReversalOfExpenseId is not null)
        {
            return OperationError.Invalid(
                "expenseId",
                "Only a posted, non-reversed expense can be paid.");
        }

        if (expense.SupplierPartyId != supplierPartyId)
        {
            return OperationError.Invalid(
                "supplierPartyId",
                "The supplier must match the expense supplier.");
        }

        if (!string.Equals(expense.Currency, currency, StringComparison.OrdinalIgnoreCase))
        {
            return OperationError.Invalid(
                "currency",
                "The payment currency must match the expense currency.");
        }

        return null;
    }

    private async Task<OperationError?> CheckWouldOverpayAsync(
        Guid expenseId,
        decimal paymentAmount,
        Guid? excludingPaymentId,
        CancellationToken cancellationToken)
    {
        var summary = await payments.GetSettlementSummaryAsync(expenseId, cancellationToken);

        if (summary is null)
        {
            return OperationError.Invalid("expenseId", "The selected expense does not exist.");
        }

        var alreadyPosted = await payments.SumPostedPaymentAmountAsync(
            expenseId,
            excludingPaymentId,
            cancellationToken);

        // When excluding a draft being updated, RemainingAmount still counts other drafts? No —
        // Remaining uses only Posted payments. Drafts are not in PostedPaymentAmount.
        // For update of a draft, excludingPaymentId does not change the sum of posted payments.
        // For create/update we compare against RemainingAmount from posted only.
        // When posting, SavePostAsync excludes this payment from the posted sum (still draft
        // until saved) so remaining must cover the full payment amount.
        var remaining = summary.ExpenseAmount - alreadyPosted;

        if (paymentAmount > remaining)
        {
            return OperationError.Conflict(
                "Payment would overpay the expense.",
                $"The remaining amount on this expense is {remaining} {summary.Currency}.");
        }

        return null;
    }

    private static SupplierPaymentDetails DetailsOf(SupplierPaymentWriteRequest request) =>
        new(
            request.ExpenseId!.Value,
            request.SupplierPartyId!.Value,
            request.FinancialAccountId!.Value,
            request.PaymentDate!.Value,
            request.Description,
            request.Amount!.Value,
            request.Currency);

    private static OperationError NotFound(Guid id) =>
        OperationError.NotFound($"No payment exists with identifier {id}.");
}
