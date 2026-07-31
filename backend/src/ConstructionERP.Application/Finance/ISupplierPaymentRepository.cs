using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Finance;

namespace ConstructionERP.Application.Finance;

/// <summary>
/// Persistence for supplier payments and the settlement movements they produce.
/// </summary>
/// <remarks>
/// Posting locks the related expense row (<c>SELECT … FOR UPDATE</c>) inside the same
/// transaction that writes the payment and movement, so two concurrent posts cannot
/// overpay the expense.
/// </remarks>
public interface ISupplierPaymentRepository
{
    Task<PagedResult<SupplierPaymentResponse>> SearchAsync(
        SupplierPaymentSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<SupplierPaymentResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<SupplierPayment?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    Task<bool> PaymentNumberExistsAsync(
        string paymentNumber,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Sum of amounts on posted, non-reversal payments for the expense (authoritative for
    /// outstanding calculation alongside the expense amount).
    /// </summary>
    Task<decimal> SumPostedPaymentAmountAsync(
        Guid expenseId,
        Guid? excludingPaymentId = null,
        CancellationToken cancellationToken = default);

    Task<ExpenseSettlementSummary?> GetSettlementSummaryAsync(
        Guid expenseId,
        CancellationToken cancellationToken = default);

    void Add(SupplierPayment payment);

    /// <summary>
    /// Commits the posted payment and its single settlement movement in one transaction, having
    /// first locked the payment's target — the expense row, or the opening-entry row — and
    /// re-checked outstanding under that lock.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The target is no longer settleable, or the payment would exceed the outstanding amount.
    /// </exception>
    Task SavePostAsync(
        SupplierPayment payment,
        FinancialMovement movement,
        CancellationToken cancellationToken = default);

    Task SaveReversalAsync(
        SupplierPayment original,
        SupplierPayment reversal,
        FinancialMovement movement,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

public sealed record SupplierPaymentSearchCriteria(
    string? Search,
    Guid? ExpenseId,
    Guid? SupplierPartyId,
    Guid? FinancialAccountId,
    PaymentStatus? Status,
    DateOnly? FromDate,
    DateOnly? ToDate,
    Pagination Pagination,
    Guid? SupplierOpeningEntryId = null);
