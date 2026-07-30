using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Finance;

namespace ConstructionERP.Application.Finance;

public sealed class CustomerCollectionService(ICustomerCollectionRepository collections,
    ICustomerReceivableRepository receivables, IFinancialAccountRepository accounts,
    TimeProvider timeProvider)
{
    public Task<PagedResult<CustomerCollectionResponse>> SearchAsync(CustomerCollectionListQuery q, CancellationToken ct = default) =>
        collections.SearchAsync(new(q.Search, q.CustomerReceivableId, q.CustomerPartyId,
            q.FinancialAccountId, q.Status, q.FromDate, q.ToDate, Pagination.From(q.Page, q.PageSize)), ct);
    public async Task<OperationResult<CustomerCollectionResponse>> GetAsync(Guid id, CancellationToken ct = default)
    { var x = await collections.FindResponseAsync(id, ct); return x is null ? OperationResult.Failure<CustomerCollectionResponse>(NotFound(id)) : OperationResult.Success(x); }
    public async Task<OperationResult<ReceivableSettlementSummary>> GetSettlementAsync(Guid id, CancellationToken ct = default)
    { var x = await collections.GetSettlementSummaryAsync(id, ct); return x is null ? OperationResult.Failure<ReceivableSettlementSummary>(OperationError.NotFound($"No customer receivable exists with identifier {id}.")) : OperationResult.Success(x); }

    public async Task<OperationResult<CustomerCollectionResponse>> CreateAsync(CustomerCollectionWriteRequest r, CancellationToken ct = default)
    {
        var context = await ResolveAsync(r, ct); if (context.Error is not null) return OperationResult.Failure<CustomerCollectionResponse>(context.Error);
        if (await WouldOvercollect(r.CustomerReceivableId!.Value, r.Amount!.Value, null, ct) is { } over) return OperationResult.Failure<CustomerCollectionResponse>(over);
        var now = timeProvider.GetUtcNow().UtcDateTime; var id = Guid.CreateVersion7(); var number = CustomerCollection.GenerateCollectionNumber(now, id);
        if (await collections.NumberExistsAsync(number, ct)) return Conflict("The generated collection number is already in use.");
        var item = CustomerCollection.CreateDraft(id, Details(r), number, now); collections.Add(item); await collections.SaveChangesAsync(ct);
        return OperationResult.Success((await collections.FindResponseAsync(id, ct))!);
    }
    public async Task<OperationResult<CustomerCollectionResponse>> UpdateAsync(Guid id, CustomerCollectionWriteRequest r, CancellationToken ct = default)
    {
        var item = await collections.FindAsync(id, ct); if (item is null) return OperationResult.Failure<CustomerCollectionResponse>(NotFound(id));
        if (item.Status != CollectionStatus.Draft) return Conflict("Only a draft collection can be modified.");
        var context = await ResolveAsync(r, ct); if (context.Error is not null) return OperationResult.Failure<CustomerCollectionResponse>(context.Error);
        if (await WouldOvercollect(r.CustomerReceivableId!.Value, r.Amount!.Value, id, ct) is { } over) return OperationResult.Failure<CustomerCollectionResponse>(over);
        item.Update(Details(r), timeProvider.GetUtcNow().UtcDateTime); await collections.SaveChangesAsync(ct);
        return OperationResult.Success((await collections.FindResponseAsync(id, ct))!);
    }
    public async Task<OperationResult<CustomerCollectionResponse>> PostAsync(Guid id, CancellationToken ct = default)
    {
        var item = await collections.FindAsync(id, ct); if (item is null) return OperationResult.Failure<CustomerCollectionResponse>(NotFound(id));
        if (item.Status != CollectionStatus.Draft) return Conflict("Only a draft collection can be posted.");
        var r = new CustomerCollectionWriteRequest(item.CustomerReceivableId, item.CustomerPartyId, item.FinancialAccountId, item.CollectionDate, item.Description, item.Amount, item.Currency);
        var context = await ResolveAsync(r, ct); if (context.Error is not null) return OperationResult.Failure<CustomerCollectionResponse>(context.Error);
        var now = timeProvider.GetUtcNow().UtcDateTime; item.Post(now);
        try { await collections.SavePostAsync(item, FinancialMovement.ForPostedCollection(item, context.Receivable!, now), item.CustomerReceivableId, ct); }
        catch (InvalidOperationException ex) { return Conflict(ex.Message); }
        return OperationResult.Success((await collections.FindResponseAsync(id, ct))!);
    }
    public async Task<OperationResult<CustomerCollectionResponse>> ReverseAsync(Guid id, CancellationToken ct = default)
    {
        var item = await collections.FindAsync(id, ct); if (item is null) return OperationResult.Failure<CustomerCollectionResponse>(NotFound(id));
        if (item.Status == CollectionStatus.Draft) return Conflict("A draft collection cannot be reversed.");
        if (item.Status == CollectionStatus.Reversed) return Conflict("This collection has already been reversed.");
        if (item.ReversalOfCollectionId is not null) return Conflict("A reversal counter-record cannot itself be reversed.");
        var receivable = await receivables.FindAsync(item.CustomerReceivableId, ct);
        if (receivable is null) return Conflict("The related receivable no longer exists.");
        var now = timeProvider.GetUtcNow().UtcDateTime; item.MarkReversed(now); var reversalId = Guid.CreateVersion7();
        var number = CustomerCollection.GenerateCollectionNumber(now, reversalId);
        if (await collections.NumberExistsAsync(number, ct)) return Conflict("The generated collection number is already in use.");
        var reversal = CustomerCollection.CreateReversal(reversalId, item, number, now);
        try { await collections.SaveReversalAsync(item, reversal, FinancialMovement.ForReversedCollection(item, reversal, receivable, now), item.CustomerReceivableId, ct); }
        catch (InvalidOperationException ex) { return Conflict(ex.Message); }
        return OperationResult.Success((await collections.FindResponseAsync(id, ct))!);
    }

    private async Task<(OperationError? Error, CustomerReceivable? Receivable)> ResolveAsync(CustomerCollectionWriteRequest r, CancellationToken ct)
    {
        var rec = await receivables.FindAsync(r.CustomerReceivableId!.Value, ct);
        if (rec is null) return (OperationError.Invalid("customerReceivableId", "The selected receivable does not exist."), null);
        if (rec.Status != ReceivableStatus.Posted || rec.ReversalOfReceivableId is not null) return (OperationError.Invalid("customerReceivableId", "Only a posted, non-reversed receivable can be collected."), null);
        if (rec.CustomerPartyId != r.CustomerPartyId) return (OperationError.Invalid("customerPartyId", "The customer must match the receivable customer."), null);
        var account = await accounts.FindAsync(r.FinancialAccountId!.Value, ct);
        if (account is null || !account.IsAssignable) return (OperationError.Invalid("financialAccountId", "The selected financial account is archived or unavailable."), null);
        if (rec.Currency != r.Currency || account.Currency != r.Currency) return (OperationError.Invalid("currency", "Receivable, collection and account currencies must match."), null);
        return (null, rec);
    }
    private async Task<OperationError?> WouldOvercollect(Guid id, decimal amount, Guid? exclude, CancellationToken ct)
    { var s = await collections.GetSettlementSummaryAsync(id, ct); if (s is null) return OperationError.Invalid("customerReceivableId", "The selected receivable does not exist."); var posted = await collections.SumPostedAsync(id, exclude, ct); return amount > s.ReceivableAmount - posted ? OperationError.Conflict("Collection would exceed the receivable.", $"The remaining amount is {s.ReceivableAmount - posted} {s.Currency}.") : null; }
    private static CustomerCollectionDetails Details(CustomerCollectionWriteRequest r) => new(r.CustomerReceivableId!.Value, r.CustomerPartyId!.Value, r.FinancialAccountId!.Value, r.CollectionDate!.Value, r.Description, r.Amount!.Value, r.Currency);
    private static OperationError NotFound(Guid id) => OperationError.NotFound($"No customer collection exists with identifier {id}.");
    private static OperationResult<CustomerCollectionResponse> Conflict(string detail) => OperationResult.Failure<CustomerCollectionResponse>(OperationError.Conflict("Collection operation conflict.", detail));
}
