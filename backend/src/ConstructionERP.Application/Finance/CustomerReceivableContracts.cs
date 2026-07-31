using ConstructionERP.Domain.Finance;

namespace ConstructionERP.Application.Finance;

public sealed record CustomerReceivableResponse(Guid Id, string ReceivableNumber,
    Guid CustomerPartyId, string? CustomerDisplayName, Guid? ProjectId, string? ProjectCode,
    string? ProjectName, DateOnly ReceivableDate, DateOnly? DueDate, string Description,
    decimal Amount, string Currency, ReceivableStatus Status, Guid? ReversalOfReceivableId,
    DateTime CreatedAtUtc, DateTime UpdatedAtUtc, DateTime? PostedAtUtc, DateTime? ReversedAtUtc);

public sealed record CustomerReceivableWriteRequest(Guid? CustomerPartyId, Guid? ProjectId,
    DateOnly? ReceivableDate, DateOnly? DueDate, string? Description, decimal? Amount,
    string? Currency = Currencies.Try);

public sealed record CustomerReceivableListQuery(string? Search = null, Guid? CustomerPartyId = null,
    Guid? ProjectId = null, ReceivableStatus? Status = null, DateOnly? FromDate = null,
    DateOnly? ToDate = null, DateOnly? DueFromDate = null, DateOnly? DueToDate = null,
    int? Page = null, int? PageSize = null);

public sealed record ReceivableSettlementSummary(Guid CustomerReceivableId, decimal ReceivableAmount,
    decimal PostedCollectionAmount, decimal RemainingAmount, bool IsFullyCollected, string Currency);
