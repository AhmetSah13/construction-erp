using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

/// <summary>
/// How the Products use cases reach storage.
/// </summary>
/// <remarks>
/// Specific rather than generic (CLAUDE.md rule 7). Reads that only feed a response return the
/// response shape so the base unit's code can be resolved by the same SQL statement instead of
/// a second round trip per row.
/// </remarks>
public interface IProductRepository
{
    Task<PagedResult<ProductResponse>> SearchAsync(
        ProductSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    /// <summary>Reads a product for display. Returns <c>null</c> when it does not exist.</summary>
    Task<ProductResponse?> FindResponseAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Loads a product for modification. Returns <c>null</c> when it does not exist.</summary>
    Task<Product?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether another product already uses this code, compared case-insensitively.
    /// </summary>
    /// <param name="excludedProductId">
    /// The product being updated, so that keeping its own code is not reported as a clash.
    /// </param>
    Task<bool> CodeExistsAsync(
        string code,
        Guid? excludedProductId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves a product code to its identifier, compared case-insensitively. Returns
    /// <c>null</c> when no product uses that code, archived or not — the caller decides what to
    /// do with an archived match by loading it through <see cref="FindAsync"/>.
    /// </summary>
    Task<Guid?> FindIdByCodeAsync(string code, CancellationToken cancellationToken = default);

    void Add(Product product);

    Task SaveCreateAsync(Product product, CancellationToken cancellationToken = default);

    Task SaveUpdateAsync(
        Product product,
        Guid previousBaseUnitOfMeasureId,
        CancellationToken cancellationToken = default);

    Task SaveArchiveAsync(Product product, CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>The filter behind <c>GET /api/inventory/products</c>.</summary>
public sealed record ProductSearchCriteria(
    string? Search,
    Guid? BaseUnitOfMeasureId,
    bool IncludeArchived,
    Pagination Pagination);
