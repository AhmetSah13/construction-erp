using ConstructionERP.Domain.Finance;

namespace ConstructionERP.Application.Finance;

/// <summary>An opening entry as returned by the API, with its target resolved for display.</summary>
public sealed record FinancialOpeningEntryResponse(
    Guid Id,
    string OpeningNumber,
    FinancialOpeningEntryType Type,
    Guid? PartyId,
    string? PartyDisplayName,
    Guid? FinancialAccountId,
    string? FinancialAccountCode,
    string? FinancialAccountName,
    Guid? ProjectId,
    string? ProjectCode,
    string? ProjectName,
    DateOnly OpeningDate,
    string Description,
    decimal Amount,
    string Currency,
    FinancialOpeningEntryStatus Status,
    Guid? ReversalOfOpeningEntryId,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    DateTime? PostedAtUtc,
    DateTime? ReversedAtUtc);

/// <summary>The create and update body of an opening entry draft.</summary>
public sealed record FinancialOpeningEntryWriteRequest(
    FinancialOpeningEntryType? Type,
    Guid? PartyId,
    Guid? FinancialAccountId,
    Guid? ProjectId,
    DateOnly? OpeningDate,
    string? Description,
    decimal? Amount,
    string? Currency = Currencies.Try);

/// <summary>
/// Derived settlement view for a posted opening entry. Nothing here is stored on the entry row.
/// </summary>
/// <remarks>
/// A supplier payable opening is settled by supplier payments, so
/// <see cref="PostedPaymentAmount"/> carries the figure and <see cref="PostedCollectionAmount"/>
/// stays zero. A customer receivable opening is the mirror image. Account balance openings are
/// not settlement targets at all and never produce this response.
/// </remarks>
public sealed record OpeningEntrySettlementSummary(
    Guid FinancialOpeningEntryId,
    FinancialOpeningEntryType Type,
    decimal OpeningAmount,
    decimal PostedPaymentAmount,
    decimal PostedCollectionAmount,
    decimal RemainingAmount,
    bool IsFullySettled,
    string Currency);

/// <summary>The filter behind <c>GET /api/financial-opening-entries</c>.</summary>
public sealed record FinancialOpeningEntryListQuery(
    string? Search = null,
    FinancialOpeningEntryType? Type = null,
    Guid? PartyId = null,
    Guid? FinancialAccountId = null,
    Guid? ProjectId = null,
    FinancialOpeningEntryStatus? Status = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int? Page = null,
    int? PageSize = null);
