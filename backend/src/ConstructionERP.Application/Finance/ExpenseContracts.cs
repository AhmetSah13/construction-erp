using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Finance;

namespace ConstructionERP.Application.Finance;

public sealed record ExpenseResponse(
    Guid Id,
    string ExpenseNumber,
    Guid SupplierPartyId,
    string? SupplierDisplayName,
    Guid? ProjectId,
    string? ProjectCode,
    string? ProjectName,
    DateOnly ExpenseDate,
    string Description,
    decimal Amount,
    string Currency,
    ExpenseStatus Status,
    ExpenseSourceType SourceType,
    Guid? SourceDocumentId,
    Guid? ReversalOfExpenseId,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    DateTime? PostedAtUtc,
    DateTime? ReversedAtUtc);

/// <summary>The body of both <c>POST /api/expenses</c> and <c>PUT /api/expenses/{id}</c>.</summary>
public sealed record ExpenseWriteRequest(
    Guid? SupplierPartyId,
    Guid? ProjectId,
    DateOnly? ExpenseDate,
    string? Description,
    decimal? Amount,
    string? Currency = Currencies.Try);

/// <summary>The filter behind <c>GET /api/expenses</c>.</summary>
public sealed record ExpenseListQuery(
    string? Search = null,
    Guid? SupplierPartyId = null,
    Guid? ProjectId = null,
    ExpenseStatus? Status = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int? Page = null,
    int? PageSize = null);

public sealed record FinancialMovementResponse(
    Guid Id,
    Guid PartyId,
    Guid? ProjectId,
    FinancialMovementKind Kind,
    decimal SignedAmount,
    string Currency,
    Guid ExpenseId,
    string Description,
    DateOnly ValueDate,
    DateTime RecordedAtUtc);
