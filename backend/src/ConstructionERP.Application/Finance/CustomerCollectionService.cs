using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Finance;

namespace ConstructionERP.Application.Finance;

/// <summary>
/// Customer collection use cases. A collection settles exactly one receivable source: a posted
/// receivable, or a posted customer opening receivable (ADR-010). Both paths share the
/// lifecycle, the over-collection rule and the settlement movement.
/// </summary>
public sealed class CustomerCollectionService(ICustomerCollectionRepository collections,
    ICustomerReceivableRepository receivables, IFinancialOpeningEntryRepository openingEntries,
    IFinancialAccountRepository accounts, TimeProvider timeProvider)
{
    public Task<PagedResult<CustomerCollectionResponse>> SearchAsync(CustomerCollectionListQuery q, CancellationToken ct = default) =>
        collections.SearchAsync(new(q.Search, q.CustomerReceivableId, q.CustomerPartyId,
            q.FinancialAccountId, q.Status, q.FromDate, q.ToDate, Pagination.From(q.Page, q.PageSize),
            q.CustomerOpeningEntryId), ct);

    public async Task<OperationResult<CustomerCollectionResponse>> GetAsync(Guid id, CancellationToken ct = default)
    { var x = await collections.FindResponseAsync(id, ct); return x is null ? OperationResult.Failure<CustomerCollectionResponse>(NotFound(id)) : OperationResult.Success(x); }

    public async Task<OperationResult<ReceivableSettlementSummary>> GetSettlementAsync(Guid id, CancellationToken ct = default)
    { var x = await collections.GetSettlementSummaryAsync(id, ct); return x is null ? OperationResult.Failure<ReceivableSettlementSummary>(OperationError.NotFound($"No customer receivable exists with identifier {id}.")) : OperationResult.Success(x); }

    public async Task<OperationResult<CustomerCollectionResponse>> CreateAsync(CustomerCollectionWriteRequest r, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(r);
        if (await ValidateTargetAsync(r, null, ct) is { } error) return OperationResult.Failure<CustomerCollectionResponse>(error);
        var now = timeProvider.GetUtcNow().UtcDateTime; var id = Guid.CreateVersion7(); var number = CustomerCollection.GenerateCollectionNumber(now, id);
        if (await collections.NumberExistsAsync(number, ct)) return Conflict("The generated collection number is already in use.");
        collections.Add(CustomerCollection.CreateDraft(id, Details(r), number, now)); await collections.SaveChangesAsync(ct);
        return OperationResult.Success((await collections.FindResponseAsync(id, ct))!);
    }

    public async Task<OperationResult<CustomerCollectionResponse>> UpdateAsync(Guid id, CustomerCollectionWriteRequest r, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(r);
        var item = await collections.FindAsync(id, ct); if (item is null) return OperationResult.Failure<CustomerCollectionResponse>(NotFound(id));
        if (item.Status != CollectionStatus.Draft) return Conflict("Only a draft collection can be modified.");
        if (await ValidateTargetAsync(r, id, ct) is { } error) return OperationResult.Failure<CustomerCollectionResponse>(error);
        item.Update(Details(r), timeProvider.GetUtcNow().UtcDateTime); await collections.SaveChangesAsync(ct);
        return OperationResult.Success((await collections.FindResponseAsync(id, ct))!);
    }

    public async Task<OperationResult<CustomerCollectionResponse>> PostAsync(Guid id, CancellationToken ct = default)
    {
        var item = await collections.FindAsync(id, ct); if (item is null) return OperationResult.Failure<CustomerCollectionResponse>(NotFound(id));
        if (item.Status != CollectionStatus.Draft) return Conflict("Only a draft collection can be posted.");
        // Re-checked because posting is what creates the financial effect; SavePostAsync runs
        // the outstanding rule again under FOR UPDATE.
        if (await ValidateTargetAsync(ToRequest(item), item.Id, ct) is { } error) return OperationResult.Failure<CustomerCollectionResponse>(error);
        var now = timeProvider.GetUtcNow().UtcDateTime; item.Post(now);
        FinancialMovement movement;
        if (item.CustomerOpeningEntryId is { } openingEntryId)
        {
            var entry = await openingEntries.FindAsync(openingEntryId, ct);
            if (entry is null) return OperationResult.Failure<CustomerCollectionResponse>(
                OperationError.Invalid("customerOpeningEntryId", "The selected opening entry does not exist."));
            movement = FinancialMovement.ForPostedCollectionAgainstOpening(item, entry, now);
        }
        else
        {
            var receivable = await receivables.FindAsync(item.CustomerReceivableId!.Value, ct);
            if (receivable is null) return OperationResult.Failure<CustomerCollectionResponse>(
                OperationError.Invalid("customerReceivableId", "The selected receivable does not exist."));
            movement = FinancialMovement.ForPostedCollection(item, receivable, now);
        }
        try { await collections.SavePostAsync(item, movement, ct); }
        catch (InvalidOperationException ex) { return Conflict(ex.Message); }
        return OperationResult.Success((await collections.FindResponseAsync(id, ct))!);
    }

    public async Task<OperationResult<CustomerCollectionResponse>> ReverseAsync(Guid id, CancellationToken ct = default)
    {
        var item = await collections.FindAsync(id, ct); if (item is null) return OperationResult.Failure<CustomerCollectionResponse>(NotFound(id));
        if (item.Status == CollectionStatus.Draft) return Conflict("A draft collection cannot be reversed.");
        if (item.Status == CollectionStatus.Reversed) return Conflict("This collection has already been reversed.");
        if (item.ReversalOfCollectionId is not null) return Conflict("A reversal counter-record cannot itself be reversed.");
        CustomerReceivable? receivable = null; FinancialOpeningEntry? entry = null;
        if (item.CustomerOpeningEntryId is { } openingEntryId)
        {
            entry = await openingEntries.FindAsync(openingEntryId, ct);
            if (entry is null) return Conflict("The related opening entry no longer exists.");
        }
        else
        {
            receivable = await receivables.FindAsync(item.CustomerReceivableId!.Value, ct);
            if (receivable is null) return Conflict("The related receivable no longer exists.");
        }
        var now = timeProvider.GetUtcNow().UtcDateTime; item.MarkReversed(now); var reversalId = Guid.CreateVersion7();
        var number = CustomerCollection.GenerateCollectionNumber(now, reversalId);
        if (await collections.NumberExistsAsync(number, ct)) return Conflict("The generated collection number is already in use.");
        var reversal = CustomerCollection.CreateReversal(reversalId, item, number, now);
        var movement = entry is null
            ? FinancialMovement.ForReversedCollection(item, reversal, receivable!, now)
            : FinancialMovement.ForReversedCollectionAgainstOpening(item, reversal, entry, now);
        try { await collections.SaveReversalAsync(item, reversal, movement, ct); }
        catch (InvalidOperationException ex) { return Conflict(ex.Message); }
        return OperationResult.Success((await collections.FindResponseAsync(id, ct))!);
    }

    private async Task<OperationError?> ValidateTargetAsync(CustomerCollectionWriteRequest r, Guid? exclude, CancellationToken ct)
    {
        if (r.CustomerReceivableId is not null == (r.CustomerOpeningEntryId is not null))
            return OperationError.Invalid("customerReceivableId",
                "Supply exactly one target: either customerReceivableId or customerOpeningEntryId.");
        var account = await accounts.FindAsync(r.FinancialAccountId!.Value, ct);
        if (account is null || !account.IsAssignable) return OperationError.Invalid("financialAccountId", "The selected financial account is archived or unavailable.");
        if (!string.Equals(account.Currency, r.Currency, StringComparison.OrdinalIgnoreCase))
            return OperationError.Invalid("currency", "The collection currency must match the financial account currency.");
        return r.CustomerOpeningEntryId is { } openingEntryId
            ? await ValidateOpeningTargetAsync(r, openingEntryId, exclude, ct)
            : await ValidateReceivableTargetAsync(r, r.CustomerReceivableId!.Value, exclude, ct);
    }

    private async Task<OperationError?> ValidateReceivableTargetAsync(
        CustomerCollectionWriteRequest r, Guid receivableId, Guid? exclude, CancellationToken ct)
    {
        var rec = await receivables.FindAsync(receivableId, ct);
        if (rec is null) return OperationError.Invalid("customerReceivableId", "The selected receivable does not exist.");
        if (rec.Status != ReceivableStatus.Posted || rec.ReversalOfReceivableId is not null) return OperationError.Invalid("customerReceivableId", "Only a posted, non-reversed receivable can be collected.");
        if (rec.CustomerPartyId != r.CustomerPartyId) return OperationError.Invalid("customerPartyId", "The customer must match the receivable customer.");
        if (!string.Equals(rec.Currency, r.Currency, StringComparison.OrdinalIgnoreCase)) return OperationError.Invalid("currency", "Receivable, collection and account currencies must match.");
        var posted = await collections.SumPostedAsync(receivableId, exclude, ct);
        var remaining = rec.Amount - posted;
        return r.Amount!.Value > remaining
            ? OperationError.Conflict("Collection would exceed the receivable.", $"The remaining amount is {remaining} {rec.Currency}.")
            : null;
    }

    private async Task<OperationError?> ValidateOpeningTargetAsync(
        CustomerCollectionWriteRequest r, Guid openingEntryId, Guid? exclude, CancellationToken ct)
    {
        var entry = await openingEntries.FindAsync(openingEntryId, ct);
        if (entry is null) return OperationError.Invalid("customerOpeningEntryId", "The selected opening entry does not exist.");
        if (entry.Type != FinancialOpeningEntryType.CustomerReceivable)
            return OperationError.Invalid("customerOpeningEntryId", "Only a customer receivable opening entry can be settled by a collection.");
        if (!entry.IsActivePostedOpening)
            return OperationError.Invalid("customerOpeningEntryId", "Only a posted, non-reversed opening entry can be collected.");
        if (entry.PartyId != r.CustomerPartyId) return OperationError.Invalid("customerPartyId", "The customer must match the opening entry party.");
        if (!string.Equals(entry.Currency, r.Currency, StringComparison.OrdinalIgnoreCase))
            return OperationError.Invalid("currency", "The collection currency must match the opening entry currency.");
        var posted = await openingEntries.SumPostedSettlementAmountAsync(openingEntryId, exclude, ct);
        var remaining = entry.Amount - posted;
        return r.Amount!.Value > remaining
            ? OperationError.Conflict("Collection would exceed the opening receivable.", $"The remaining amount on this opening entry is {remaining} {entry.Currency}.")
            : null;
    }

    private static CustomerCollectionDetails Details(CustomerCollectionWriteRequest r) => new(
        r.CustomerReceivableId, r.CustomerOpeningEntryId, r.CustomerPartyId!.Value,
        r.FinancialAccountId!.Value, r.CollectionDate!.Value, r.Description, r.Amount!.Value, r.Currency);

    private static CustomerCollectionWriteRequest ToRequest(CustomerCollection item) => new(
        item.CustomerReceivableId, item.CustomerPartyId, item.FinancialAccountId,
        item.CollectionDate, item.Description, item.Amount, item.Currency, item.CustomerOpeningEntryId);

    private static OperationError NotFound(Guid id) => OperationError.NotFound($"No customer collection exists with identifier {id}.");
    private static OperationResult<CustomerCollectionResponse> Conflict(string detail) => OperationResult.Failure<CustomerCollectionResponse>(OperationError.Conflict("Collection operation conflict.", detail));
}
