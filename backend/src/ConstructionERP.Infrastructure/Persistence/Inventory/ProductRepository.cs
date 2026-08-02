using ConstructionERP.Application.Common;
using ConstructionERP.Application.Inventory;
using Microsoft.EntityFrameworkCore;
using ProductEntity = ConstructionERP.Domain.Inventory.Product;

namespace ConstructionERP.Infrastructure.Persistence.Inventory;

/// <summary>
/// The Entity Framework Core implementation of <see cref="IProductRepository"/>.
/// </summary>
internal sealed class ProductRepository(ConstructionErpDbContext dbContext) : IProductRepository
{
    public async Task<PagedResult<ProductResponse>> SearchAsync(
        ProductSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = dbContext.Products.AsNoTracking();

        if (!criteria.IncludeArchived)
        {
            query = query.Where(product => !product.IsArchived);
        }

        if (criteria.BaseUnitOfMeasureId is { } baseUnitOfMeasureId)
        {
            query = query.Where(product => product.BaseUnitOfMeasureId == baseUnitOfMeasureId);
        }

        if (!string.IsNullOrWhiteSpace(criteria.Search))
        {
            // ILIKE is PostgreSQL's case-insensitive LIKE. Escaping keeps a literal '%' or '_'
            // in the search term from turning into a wildcard.
            var pattern = $"%{Like.Escape(criteria.Search.Trim())}%";

            query = query.Where(product =>
                EF.Functions.ILike(product.Code, pattern, Like.EscapeCharacter)
                || EF.Functions.ILike(product.Name, pattern, Like.EscapeCharacter)
                || (product.Barcode != null
                    && EF.Functions.ILike(product.Barcode, pattern, Like.EscapeCharacter)));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await ToResponses(query.OrderBy(product => product.NormalizedCode))
            .Skip(criteria.Pagination.Skip)
            .Take(criteria.Pagination.PageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<ProductResponse>(
            items,
            criteria.Pagination.Page,
            criteria.Pagination.PageSize,
            totalCount);
    }

    public async Task<ProductResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        await ToResponses(dbContext.Products.AsNoTracking().Where(product => product.Id == id))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<ProductEntity?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        await dbContext.Products.FirstOrDefaultAsync(product => product.Id == id, cancellationToken);

    public async Task<bool> CodeExistsAsync(
        string code,
        Guid? excludedProductId = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedCode = ProductEntity.NormalizeCode(code);

        // Matches the unique index on NormalizedCode, so the check is an index seek and asks
        // exactly the question the database will answer again when the row is written.
        return await dbContext.Products.AnyAsync(
            product => product.NormalizedCode == normalizedCode
                       && (excludedProductId == null || product.Id != excludedProductId),
            cancellationToken);
    }

    public void Add(ProductEntity product) => dbContext.Products.Add(product);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);

    /// <summary>
    /// Projects to the response shape and resolves the base unit's code with a correlated
    /// subquery, so a page of products is still a single round trip.
    /// </summary>
    private IQueryable<ProductResponse> ToResponses(IQueryable<ProductEntity> query) =>
        query.Select(product => new ProductResponse(
            product.Id,
            product.Code,
            product.Name,
            product.BaseUnitOfMeasureId,
            dbContext.UnitsOfMeasure
                .Where(unitOfMeasure => unitOfMeasure.Id == product.BaseUnitOfMeasureId)
                .Select(unitOfMeasure => unitOfMeasure.Code)
                .FirstOrDefault(),
            product.Barcode,
            product.IsArchived,
            product.CreatedAtUtc,
            product.UpdatedAtUtc));
}
