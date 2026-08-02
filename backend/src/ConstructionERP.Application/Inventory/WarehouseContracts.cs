namespace ConstructionERP.Application.Inventory;

/// <summary>A warehouse as returned by every warehouse endpoint, in lists and singly.</summary>
public sealed record WarehouseResponse(
    Guid Id,
    string Code,
    string Name,
    bool IsArchived,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

/// <summary>
/// The body of <c>POST /api/inventory/warehouses</c> and <c>PUT /api/inventory/warehouses/{id}</c>.
/// </summary>
/// <remarks>
/// One type for both, because <c>PUT</c> replaces the record in full and the two bodies must
/// satisfy the same rules.
/// </remarks>
public sealed record WarehouseWriteRequest(string? Code, string? Name);

/// <summary>The query string of <c>GET /api/inventory/warehouses</c>.</summary>
public sealed record WarehouseListQuery(
    string? Search = null,
    bool? IncludeArchived = null,
    int? Page = null,
    int? PageSize = null);
