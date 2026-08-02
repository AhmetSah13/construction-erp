using ConstructionERP.Application.Common;
using ConstructionERP.Application.Inventory;
using Microsoft.EntityFrameworkCore;
using WarehouseEntity = ConstructionERP.Domain.Inventory.Warehouse;

namespace ConstructionERP.Infrastructure.Persistence.Inventory;

/// <summary>
/// The Entity Framework Core implementation of <see cref="IWarehouseRepository"/>.
/// </summary>
internal sealed class WarehouseRepository(ConstructionErpDbContext dbContext) : IWarehouseRepository
{
    public async Task<PagedResult<WarehouseResponse>> SearchAsync(
        WarehouseSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = dbContext.Warehouses.AsNoTracking();

        if (!criteria.IncludeArchived)
        {
            query = query.Where(warehouse => !warehouse.IsArchived);
        }

        if (!string.IsNullOrWhiteSpace(criteria.Search))
        {
            // ILIKE is PostgreSQL's case-insensitive LIKE. Escaping keeps a literal '%' or '_'
            // in the search term from turning into a wildcard.
            var pattern = $"%{Like.Escape(criteria.Search.Trim())}%";

            query = query.Where(warehouse =>
                EF.Functions.ILike(warehouse.Code, pattern, Like.EscapeCharacter)
                || EF.Functions.ILike(warehouse.Name, pattern, Like.EscapeCharacter));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await ToResponses(query.OrderBy(warehouse => warehouse.NormalizedCode))
            .Skip(criteria.Pagination.Skip)
            .Take(criteria.Pagination.PageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<WarehouseResponse>(
            items,
            criteria.Pagination.Page,
            criteria.Pagination.PageSize,
            totalCount);
    }

    public async Task<WarehouseResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        await ToResponses(dbContext.Warehouses.AsNoTracking().Where(warehouse => warehouse.Id == id))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<WarehouseEntity?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        await dbContext.Warehouses.FirstOrDefaultAsync(warehouse => warehouse.Id == id, cancellationToken);

    public async Task<bool> CodeExistsAsync(
        string code,
        Guid? excludedWarehouseId = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedCode = WarehouseEntity.NormalizeCode(code);

        // Matches the unique index on NormalizedCode, so the check is an index seek and asks
        // exactly the question the database will answer again when the row is written.
        return await dbContext.Warehouses.AnyAsync(
            warehouse => warehouse.NormalizedCode == normalizedCode
                         && (excludedWarehouseId == null || warehouse.Id != excludedWarehouseId),
            cancellationToken);
    }

    public void Add(WarehouseEntity warehouse) => dbContext.Warehouses.Add(warehouse);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);

    private static IQueryable<WarehouseResponse> ToResponses(IQueryable<WarehouseEntity> query) =>
        query.Select(warehouse => new WarehouseResponse(
            warehouse.Id,
            warehouse.Code,
            warehouse.Name,
            warehouse.IsArchived,
            warehouse.CreatedAtUtc,
            warehouse.UpdatedAtUtc));
}
