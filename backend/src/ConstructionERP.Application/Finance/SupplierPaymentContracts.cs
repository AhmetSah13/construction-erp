using ConstructionERP.Domain.Finance;

namespace ConstructionERP.Application.Finance;

public sealed record SupplierPaymentResponse(
    Guid Id,
    string PaymentNumber,
    Guid ExpenseId,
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
    DateTime? ReversedAtUtc);

public sealed record SupplierPaymentWriteRequest(
    Guid? ExpenseId,
    Guid? SupplierPartyId,
    Guid? FinancialAccountId,
    DateOnly? PaymentDate,
    string? Description,
    decimal? Amount,
    string? Currency = Currencies.Try);

public sealed record SupplierPaymentListQuery(
    string? Search = null,
    Guid? ExpenseId = null,
    Guid? SupplierPartyId = null,
    Guid? FinancialAccountId = null,
    PaymentStatus? Status = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int? Page = null,
    int? PageSize = null);

/// <summary>
/// Derived settlement view for a posted expense. Nothing here is stored on the expense row.
/// </summary>
public sealed record ExpenseSettlementSummary(
    Guid ExpenseId,
    decimal ExpenseAmount,
    decimal PostedPaymentAmount,
    decimal RemainingAmount,
    bool IsFullySettled,
    string Currency);
