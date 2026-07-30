using ConstructionERP.Application.Common;
using ConstructionERP.Application.Finance;
using ConstructionERP.Domain.Finance;
using Microsoft.EntityFrameworkCore;

namespace ConstructionERP.Infrastructure.Persistence.Finance;

internal sealed class FinancialAccountRepository(ConstructionErpDbContext dbContext)
    : IFinancialAccountRepository
{
    public async Task<PagedResult<FinancialAccountResponse>> SearchAsync(
        FinancialAccountSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = dbContext.FinancialAccounts.AsNoTracking();

        if (!criteria.IncludeArchived)
        {
            query = query.Where(account => !account.IsArchived);
        }

        if (criteria.Type is { } type)
        {
            query = query.Where(account => account.Type == type);
        }

        if (!string.IsNullOrWhiteSpace(criteria.Search))
        {
            var pattern = $"%{Like.Escape(criteria.Search.Trim())}%";

            query = query.Where(account =>
                EF.Functions.ILike(account.Code, pattern, Like.EscapeCharacter)
                || EF.Functions.ILike(account.Name, pattern, Like.EscapeCharacter));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(account => account.NormalizedCode)
            .Skip(criteria.Pagination.Skip)
            .Take(criteria.Pagination.PageSize)
            .Select(account => new FinancialAccountResponse(
                account.Id,
                account.Code,
                account.Name,
                account.Type,
                account.Currency,
                account.IsArchived,
                account.CreatedAtUtc,
                account.UpdatedAtUtc))
            .ToListAsync(cancellationToken);

        return new PagedResult<FinancialAccountResponse>(
            items,
            criteria.Pagination.Page,
            criteria.Pagination.PageSize,
            totalCount);
    }

    public async Task<FinancialAccountResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var account = await dbContext.FinancialAccounts
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

        return account is null ? null : ToResponse(account);
    }

    public Task<FinancialAccount?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        dbContext.FinancialAccounts.FirstOrDefaultAsync(account => account.Id == id, cancellationToken);

    public async Task<bool> CodeExistsAsync(
        string code,
        Guid? excludedAccountId = null,
        CancellationToken cancellationToken = default)
    {
        var normalized = FinancialAccount.NormalizeCode(code);

        return await dbContext.FinancialAccounts.AnyAsync(
            account => account.NormalizedCode == normalized
                       && (excludedAccountId == null || account.Id != excludedAccountId),
            cancellationToken);
    }

    public void Add(FinancialAccount account) => dbContext.FinancialAccounts.Add(account);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);

    private static FinancialAccountResponse ToResponse(FinancialAccount account) =>
        new(
            account.Id,
            account.Code,
            account.Name,
            account.Type,
            account.Currency,
            account.IsArchived,
            account.CreatedAtUtc,
            account.UpdatedAtUtc);
}
