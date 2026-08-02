using ConstructionERP.Domain.Finance;

namespace ConstructionERP.Application.Finance;

/// <summary>
/// A supplier payment. Exactly one of <paramref name="ExpenseId"/> and
/// <paramref name="SupplierOpeningEntryId"/> is populated; both authoritative identifiers are
/// exposed so callers never have to read a reference-number prefix to know the target.
/// </summary>
public sealed record SupplierPaymentResponse(
    Guid Id,
    string PaymentNumber,
    Guid? ExpenseId,
    string? ExpenseNumber,
    Guid SupplierPartyId,
    string? SupplierDisplayName,
    Guid FinancialAccountId,
    string? FinancialAccountCode,
    DateOnly PaymentDate,
    string? Description,
    decimal Amount,
    string Currency,
    PaymentStatus Status,
    Guid? ReversalOfPaymentId,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    DateTime? PostedAtUtc,
    DateTime? ReversedAtUtc,
    Guid? SupplierOpeningEntryId = null,
    string? SupplierOpeningNumber = null);

/// <summary>
/// The create and update body of a payment draft. Exactly one target must be supplied:
/// <paramref name="ExpenseId"/> for a posted expense, or
/// <paramref name="SupplierOpeningEntryId"/> for a posted supplier opening payable.
/// </summary>
/// <remarks>
/// <paramref name="SupplierOpeningEntryId"/> is optional and defaulted, so a client that has
/// only ever sent <c>ExpenseId</c> keeps working unchanged.
/// </remarks>
public sealed record SupplierPaymentWriteRequest(
    Guid? ExpenseId,
    Guid? SupplierPartyId,
    Guid? FinancialAccountId,
    DateOnly? PaymentDate,
    string? Description,
    decimal? Amount,
    string? Currency = Currencies.Try,
    Guid? SupplierOpeningEntryId = null);

public sealed record SupplierPaymentListQuery(
    string? Search = null,
    Guid? ExpenseId = null,
    Guid? SupplierPartyId = null,
    Guid? FinancialAccountId = null,
    PaymentStatus? Status = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int? Page = null,
    int? PageSize = null,
    Guid? SupplierOpeningEntryId = null);

/// <summary>
/// Derived settlement view for a posted expense. Nothing here is stored on the expense row.
/// </summary>
/// <remarks>
/// <c>ExpenseAmount - PostedPaymentAmount - SupplierReturnCreditAmount = RemainingAmount</c>
/// (before the zero clamp). <see cref="SupplierReturnCreditAmount"/> is the net posted supplier
/// return credit against this expense — zero for an expense no return has ever touched.
/// </remarks>
public sealed record ExpenseSettlementSummary(
    Guid ExpenseId,
    decimal ExpenseAmount,
    decimal PostedPaymentAmount,
    decimal SupplierReturnCreditAmount,
    decimal RemainingAmount,
    bool IsFullySettled,
    string Currency);
