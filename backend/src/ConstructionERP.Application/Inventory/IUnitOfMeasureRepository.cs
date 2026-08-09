using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

/// <summary>
/// How the UnitsOfMeasure use cases reach storage.
/// </summary>
/// <remarks>
/// Specific rather than generic (CLAUDE.md rule 7): one registration per aggregate, exposing
/// only the queries its use cases actually need.
/// </remarks>
public interface IUnitOfMeasureRepository
{
    Task<PagedResult<UnitOfMeasureResponse>> SearchAsync(
        UnitOfMeasureSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    /// <summary>Reads a unit of measure for display. Returns <c>null</c> when it does not exist.</summary>
    Task<UnitOfMeasureResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    /// <summary>Loads a unit of measure for modification. Returns <c>null</c> when it does not exist.</summary>
    Task<UnitOfMeasure?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether another unit of measure already uses this code, compared case-insensitively.
    /// </summary>
    /// <param name="excludedUnitOfMeasureId">
    /// The unit of measure being updated, so that keeping its own code is not reported as a clash.
    /// </param>
    Task<bool> CodeExistsAsync(
        string code,
        Guid? excludedUnitOfMeasureId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves a unit of measure code to its identifier, compared case-insensitively. Returns
    /// <c>null</c> when no unit uses that code, archived or not — the caller decides what to do
    /// with an archived match by loading it through <see cref="FindAsync"/>.
    /// </summary>
    Task<Guid?> FindIdByCodeAsync(string code, CancellationToken cancellationToken = default);

    void Add(UnitOfMeasure unitOfMeasure);

    Task SaveUpdateAsync(
        UnitOfMeasure unitOfMeasure,
        int previousQuantityScale,
        CancellationToken cancellationToken = default);

    Task SaveArchiveAsync(
        UnitOfMeasure unitOfMeasure,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>The filter behind <c>GET /api/inventory/units-of-measure</c>.</summary>
public sealed record UnitOfMeasureSearchCriteria(
    string? Search,
    bool IncludeArchived,
    Pagination Pagination);
