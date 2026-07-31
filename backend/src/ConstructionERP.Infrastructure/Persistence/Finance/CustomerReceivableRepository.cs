using ConstructionERP.Application.Common;
using ConstructionERP.Application.Finance;
using ConstructionERP.Domain.Finance;
using Microsoft.EntityFrameworkCore;

namespace ConstructionERP.Infrastructure.Persistence.Finance;

internal sealed class CustomerReceivableRepository(ConstructionErpDbContext db) : ICustomerReceivableRepository
{
    public async Task<PagedResult<CustomerReceivableResponse>> SearchAsync(CustomerReceivableSearchCriteria c, CancellationToken ct = default)
    {
        var q = db.CustomerReceivables.AsNoTracking();
        if (c.CustomerPartyId is { } customer) q = q.Where(x => x.CustomerPartyId == customer);
        if (c.ProjectId is { } project) q = q.Where(x => x.ProjectId == project);
        if (c.Status is { } status) q = q.Where(x => x.Status == status);
        if (c.FromDate is { } from) q = q.Where(x => x.ReceivableDate >= from);
        if (c.ToDate is { } to) q = q.Where(x => x.ReceivableDate <= to);
        if (c.DueFromDate is { } dueFrom) q = q.Where(x => x.DueDate >= dueFrom);
        if (c.DueToDate is { } dueTo) q = q.Where(x => x.DueDate <= dueTo);
        if (!string.IsNullOrWhiteSpace(c.Search)) { var p = $"%{Like.Escape(c.Search.Trim())}%"; q = q.Where(x => EF.Functions.ILike(x.ReceivableNumber, p, Like.EscapeCharacter) || EF.Functions.ILike(x.Description, p, Like.EscapeCharacter)); }
        var count = await q.CountAsync(ct); var items = await Responses(q.OrderByDescending(x => x.ReceivableDate).ThenByDescending(x => x.CreatedAtUtc)).Skip(c.Pagination.Skip).Take(c.Pagination.PageSize).ToListAsync(ct);
        return new(items, c.Pagination.Page, c.Pagination.PageSize, count);
    }
    public Task<CustomerReceivableResponse?> FindResponseAsync(Guid id, CancellationToken ct = default) => Responses(db.CustomerReceivables.AsNoTracking().Where(x => x.Id == id)).FirstOrDefaultAsync(ct);
    public Task<CustomerReceivable?> FindAsync(Guid id, CancellationToken ct = default) => db.CustomerReceivables.FirstOrDefaultAsync(x => x.Id == id, ct);
    public Task<bool> NumberExistsAsync(string number, CancellationToken ct = default) => db.CustomerReceivables.AnyAsync(x => x.ReceivableNumber == number, ct);
    public void Add(CustomerReceivable receivable) => db.CustomerReceivables.Add(receivable);
    public async Task SavePostAsync(CustomerReceivable receivable, FinancialMovement movement, CancellationToken ct = default)
    { await using var tx = await db.Database.BeginTransactionAsync(ct); db.FinancialMovements.Add(movement); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
    public async Task SaveReversalAsync(CustomerReceivable original, CustomerReceivable reversal, FinancialMovement movement, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""SELECT 1 FROM "CustomerReceivables" WHERE "Id" = {original.Id} FOR UPDATE""", ct);
        await db.Entry(original).ReloadAsync(ct);
        if (original.Status != ReceivableStatus.Posted || original.ReversalOfReceivableId is not null) throw new InvalidOperationException("Only an active posted receivable can be reversed.");
        var active = await db.CustomerCollections.AsNoTracking().AnyAsync(x => x.CustomerReceivableId == original.Id && x.Status == CollectionStatus.Posted && x.ReversalOfCollectionId == null, ct);
        // Only collections that target this receivable count; a collection settling an opening
        // entry never references it.
        if (active) throw new InvalidOperationException("This receivable has active posted collections. Reverse those collections first; drafts do not block reversal.");
        original.MarkReversed(reversal.CreatedAtUtc);
        db.CustomerReceivables.Add(reversal); db.FinancialMovements.Add(movement);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
    private IQueryable<CustomerReceivableResponse> Responses(IQueryable<CustomerReceivable> q) => q.Select(x => new CustomerReceivableResponse(x.Id, x.ReceivableNumber, x.CustomerPartyId,
        db.Parties.Where(p => p.Id == x.CustomerPartyId).Select(p => p.DisplayName).FirstOrDefault(), x.ProjectId,
        x.ProjectId == null ? null : db.Projects.Where(p => p.Id == x.ProjectId).Select(p => p.Code).FirstOrDefault(),
        x.ProjectId == null ? null : db.Projects.Where(p => p.Id == x.ProjectId).Select(p => p.Name).FirstOrDefault(),
        x.ReceivableDate, x.DueDate, x.Description, x.Amount, x.Currency, x.Status, x.ReversalOfReceivableId,
        x.CreatedAtUtc, x.UpdatedAtUtc, x.PostedAtUtc, x.ReversedAtUtc));
}
