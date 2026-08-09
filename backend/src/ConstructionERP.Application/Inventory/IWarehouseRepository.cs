using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

/// <summary>
/// How the Warehouses use cases reach storage.
/// </summary>
/// <remarks>
/// Specific rather than generic (CLAUDE.md rule 7): one registration per aggregate, exposing
/// only the queries its use cases actually need.
/// </remarks>
public interface IWarehouseRepository
{
    Task<PagedResult<WarehouseResponse>> SearchAsync(
        WarehouseSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    /// <summary>Reads a warehouse for display. Returns <c>null</c> when it does not exist.</summary>
    Task<WarehouseResponse?> FindResponseAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Loads a warehouse for modification. Returns <c>null</c> when it does not exist.</summary>
    Task<Warehouse?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether another warehouse already uses this code, compared case-insensitively.
    /// </summary>
    /// <param name="excludedWarehouseId">
    /// The warehouse being updated, so that keeping its own code is not reported as a clash.
    /// </param>
    Task<bool> CodeExistsAsync(
        string code,
        Guid? excludedWarehouseId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves a warehouse code to its identifier, compared case-insensitively. Returns
    /// <c>null</c> when no warehouse uses that code, archived or not — the caller decides what
    /// to do with an archived match by loading it through <see cref="FindAsync"/>.
    /// </summary>
    Task<Guid?> FindIdByCodeAsync(string code, CancellationToken cancellationToken = default);

    void Add(Warehouse warehouse);

    Task SaveArchiveAsync(Warehouse warehouse, CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>The filter behind <c>GET /api/inventory/warehouses</c>.</summary>
public sealed record WarehouseSearchCriteria(
    string? Search,
    bool IncludeArchived,
    Pagination Pagination);
