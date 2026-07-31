using ConstructionERP.Application.Common;
using ConstructionERP.Application.Finance;
using ConstructionERP.Domain.Finance;
using Microsoft.EntityFrameworkCore;

namespace ConstructionERP.Infrastructure.Persistence.Finance;

internal sealed class CustomerCollectionRepository(ConstructionErpDbContext db) : ICustomerCollectionRepository
{
    public async Task<PagedResult<CustomerCollectionResponse>> SearchAsync(CustomerCollectionSearchCriteria c, CancellationToken ct = default)
    {
        var q = db.CustomerCollections.AsNoTracking();
        if (c.CustomerReceivableId is { } rec) q = q.Where(x => x.CustomerReceivableId == rec);
        if (c.CustomerOpeningEntryId is { } opening) q = q.Where(x => x.CustomerOpeningEntryId == opening);
        if (c.CustomerPartyId is { } customer) q = q.Where(x => x.CustomerPartyId == customer);
        if (c.FinancialAccountId is { } account) q = q.Where(x => x.FinancialAccountId == account);
        if (c.Status is { } status) q = q.Where(x => x.Status == status);
        if (c.FromDate is { } from) q = q.Where(x => x.CollectionDate >= from);
        if (c.ToDate is { } to) q = q.Where(x => x.CollectionDate <= to);
        if (!string.IsNullOrWhiteSpace(c.Search)) { var p = $"%{Like.Escape(c.Search.Trim())}%"; q = q.Where(x => EF.Functions.ILike(x.CollectionNumber, p, Like.EscapeCharacter) || (x.Description != null && EF.Functions.ILike(x.Description, p, Like.EscapeCharacter))); }
        var count = await q.CountAsync(ct); var items = await Responses(q.OrderByDescending(x => x.CollectionDate).ThenByDescending(x => x.CreatedAtUtc)).Skip(c.Pagination.Skip).Take(c.Pagination.PageSize).ToListAsync(ct);
        return new(items, c.Pagination.Page, c.Pagination.PageSize, count);
    }
    public Task<CustomerCollectionResponse?> FindResponseAsync(Guid id, CancellationToken ct = default) => Responses(db.CustomerCollections.AsNoTracking().Where(x => x.Id == id)).FirstOrDefaultAsync(ct);
    public Task<CustomerCollection?> FindAsync(Guid id, CancellationToken ct = default) => db.CustomerCollections.FirstOrDefaultAsync(x => x.Id == id, ct);
    public Task<bool> NumberExistsAsync(string number, CancellationToken ct = default) => db.CustomerCollections.AnyAsync(x => x.CollectionNumber == number, ct);
    public async Task<decimal> SumPostedAsync(Guid id, Guid? exclude = null, CancellationToken ct = default)
    { var q = db.CustomerCollections.AsNoTracking().Where(x => x.CustomerReceivableId == id && x.Status == CollectionStatus.Posted && x.ReversalOfCollectionId == null); if (exclude is { } e) q = q.Where(x => x.Id != e); return await q.SumAsync(x => x.Amount, ct); }
    public async Task<ReceivableSettlementSummary?> GetSettlementSummaryAsync(Guid id, CancellationToken ct = default)
    { var r = await db.CustomerReceivables.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct); if (r is null) return null; var paid = await SumPostedAsync(id, null, ct); var remaining = r.Amount - paid; return new(id, r.Amount, paid, Math.Max(remaining, 0m), remaining <= 0m && r.Status == ReceivableStatus.Posted, r.Currency); }
    public void Add(CustomerCollection collection) => db.CustomerCollections.Add(collection);
    public async Task SavePostAsync(CustomerCollection collection, FinancialMovement movement, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(collection);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (collection.CustomerOpeningEntryId is { } openingEntryId)
            await LockOpeningEntryAndCheckRemainingAsync(collection, openingEntryId, ct);
        else
            await LockReceivableAndCheckRemainingAsync(collection, collection.CustomerReceivableId!.Value, ct);
        db.FinancialMovements.Add(movement); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }

    private async Task LockReceivableAndCheckRemainingAsync(CustomerCollection collection, Guid receivableId, CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""SELECT 1 FROM "CustomerReceivables" WHERE "Id" = {receivableId} FOR UPDATE""", ct);
        var r = await db.CustomerReceivables.AsNoTracking().FirstAsync(x => x.Id == receivableId, ct);
        if (r.Status != ReceivableStatus.Posted || r.ReversalOfReceivableId is not null) throw new InvalidOperationException("Only an active posted receivable can be collected.");
        var posted = await SumPostedAsync(receivableId, collection.Id, ct);
        if (collection.Amount > r.Amount - posted) throw new InvalidOperationException($"Collection would exceed the receivable. Remaining amount is {r.Amount - posted} {r.Currency}.");
    }

    /// <summary>
    /// Locks the same opening-entry row that opening reversal locks, so a collection cannot post
    /// while the opening it settles is being reversed.
    /// </summary>
    private async Task LockOpeningEntryAndCheckRemainingAsync(CustomerCollection collection, Guid openingEntryId, CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""SELECT 1 FROM "FinancialOpeningEntries" WHERE "Id" = {openingEntryId} FOR UPDATE""", ct);
        var entry = await db.FinancialOpeningEntries.AsNoTracking().FirstAsync(x => x.Id == openingEntryId, ct);
        if (entry.Type != FinancialOpeningEntryType.CustomerReceivable || !entry.IsActivePostedOpening)
            throw new InvalidOperationException("Only an active posted customer opening receivable can be collected.");
        var posted = await SumPostedForOpeningAsync(openingEntryId, collection.Id, ct);
        if (collection.Amount > entry.Amount - posted)
            throw new InvalidOperationException($"Collection would exceed the opening receivable. Remaining amount is {entry.Amount - posted} {entry.Currency}.");
    }

    private async Task<decimal> SumPostedForOpeningAsync(Guid openingEntryId, Guid? exclude, CancellationToken ct)
    {
        var q = db.CustomerCollections.AsNoTracking().Where(x => x.CustomerOpeningEntryId == openingEntryId
            && x.Status == CollectionStatus.Posted && x.ReversalOfCollectionId == null);
        if (exclude is { } e) q = q.Where(x => x.Id != e);
        return await q.SumAsync(x => x.Amount, ct);
    }

    public async Task SaveReversalAsync(CustomerCollection original, CustomerCollection reversal, FinancialMovement movement, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(original); ArgumentNullException.ThrowIfNull(reversal);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (original.CustomerOpeningEntryId is { } openingEntryId)
            await db.Database.ExecuteSqlInterpolatedAsync($"""SELECT 1 FROM "FinancialOpeningEntries" WHERE "Id" = {openingEntryId} FOR UPDATE""", ct);
        else
            await db.Database.ExecuteSqlInterpolatedAsync($"""SELECT 1 FROM "CustomerReceivables" WHERE "Id" = {original.CustomerReceivableId} FOR UPDATE""", ct);
        await db.Entry(original).ReloadAsync(ct);
        if (original.Status != CollectionStatus.Posted || original.ReversalOfCollectionId is not null) throw new InvalidOperationException("Only an active posted collection can be reversed.");
        original.MarkReversed(reversal.CreatedAtUtc); db.CustomerCollections.Add(reversal); db.FinancialMovements.Add(movement);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
    private IQueryable<CustomerCollectionResponse> Responses(IQueryable<CustomerCollection> q) => q.Select(x => new CustomerCollectionResponse(x.Id, x.CollectionNumber, x.CustomerReceivableId,
        db.CustomerReceivables.Where(r => r.Id == x.CustomerReceivableId).Select(r => r.ReceivableNumber).FirstOrDefault(), x.CustomerPartyId,
        db.Parties.Where(p => p.Id == x.CustomerPartyId).Select(p => p.DisplayName).FirstOrDefault(), x.FinancialAccountId,
        db.FinancialAccounts.Where(a => a.Id == x.FinancialAccountId).Select(a => a.Code).FirstOrDefault(), x.CollectionDate,
        x.Description, x.Amount, x.Currency, x.Status, x.ReversalOfCollectionId, x.CreatedAtUtc, x.UpdatedAtUtc, x.PostedAtUtc, x.ReversedAtUtc,
        x.CustomerOpeningEntryId,
        db.FinancialOpeningEntries.Where(e => e.Id == x.CustomerOpeningEntryId).Select(e => e.OpeningNumber).FirstOrDefault()));
}
