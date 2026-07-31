using ConstructionERP.Domain.Finance;

namespace ConstructionERP.Application.Finance;

/// <summary>
/// A customer collection. Exactly one of <paramref name="CustomerReceivableId"/> and
/// <paramref name="CustomerOpeningEntryId"/> is populated; both authoritative identifiers are
/// exposed so callers never have to read a reference-number prefix to know the target.
/// </summary>
public sealed record CustomerCollectionResponse(Guid Id, string CollectionNumber,
    Guid? CustomerReceivableId, string? ReceivableNumber, Guid CustomerPartyId,
    string? CustomerDisplayName, Guid FinancialAccountId, string? FinancialAccountCode,
    DateOnly CollectionDate, string? Description, decimal Amount, string Currency,
    CollectionStatus Status, Guid? ReversalOfCollectionId, DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc, DateTime? PostedAtUtc, DateTime? ReversedAtUtc,
    Guid? CustomerOpeningEntryId = null, string? CustomerOpeningNumber = null);

/// <summary>
/// The create and update body of a collection draft. Exactly one target must be supplied:
/// <paramref name="CustomerReceivableId"/> for a posted receivable, or
/// <paramref name="CustomerOpeningEntryId"/> for a posted customer opening receivable. The
/// opening field is optional and defaulted, so existing clients keep working unchanged.
/// </summary>
public sealed record CustomerCollectionWriteRequest(Guid? CustomerReceivableId,
    Guid? CustomerPartyId, Guid? FinancialAccountId, DateOnly? CollectionDate,
    string? Description, decimal? Amount, string? Currency = Currencies.Try,
    Guid? CustomerOpeningEntryId = null);

public sealed record CustomerCollectionListQuery(string? Search = null,
    Guid? CustomerReceivableId = null, Guid? CustomerPartyId = null,
    Guid? FinancialAccountId = null, CollectionStatus? Status = null,
    DateOnly? FromDate = null, DateOnly? ToDate = null, int? Page = null, int? PageSize = null,
    Guid? CustomerOpeningEntryId = null);
