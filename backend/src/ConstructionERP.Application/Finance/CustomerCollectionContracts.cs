using ConstructionERP.Domain.Finance;

namespace ConstructionERP.Application.Finance;

public sealed record CustomerCollectionResponse(Guid Id, string CollectionNumber,
    Guid CustomerReceivableId, string? ReceivableNumber, Guid CustomerPartyId,
    string? CustomerDisplayName, Guid FinancialAccountId, string? FinancialAccountCode,
    DateOnly CollectionDate, string? Description, decimal Amount, string Currency,
    CollectionStatus Status, Guid? ReversalOfCollectionId, DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc, DateTime? PostedAtUtc, DateTime? ReversedAtUtc);

public sealed record CustomerCollectionWriteRequest(Guid? CustomerReceivableId,
    Guid? CustomerPartyId, Guid? FinancialAccountId, DateOnly? CollectionDate,
    string? Description, decimal? Amount, string? Currency = Currencies.Try);

public sealed record CustomerCollectionListQuery(string? Search = null,
    Guid? CustomerReceivableId = null, Guid? CustomerPartyId = null,
    Guid? FinancialAccountId = null, CollectionStatus? Status = null,
    DateOnly? FromDate = null, DateOnly? ToDate = null, int? Page = null, int? PageSize = null);
