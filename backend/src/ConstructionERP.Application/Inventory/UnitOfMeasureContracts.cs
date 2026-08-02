namespace ConstructionERP.Application.Inventory;

/// <summary>A unit of measure as returned by every unit-of-measure endpoint, in lists and singly.</summary>
public sealed record UnitOfMeasureResponse(
    Guid Id,
    string Code,
    string Name,
    int QuantityScale,
    bool IsArchived,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

/// <summary>
/// The body of <c>POST /api/inventory/units-of-measure</c> and
/// <c>PUT /api/inventory/units-of-measure/{id}</c>.
/// </summary>
/// <remarks>
/// One type for both, because <c>PUT</c> replaces the record in full and the two bodies must
/// satisfy the same rules.
/// </remarks>
public sealed record UnitOfMeasureWriteRequest(string? Code, string? Name, int QuantityScale = 6);

/// <summary>The query string of <c>GET /api/inventory/units-of-measure</c>.</summary>
public sealed record UnitOfMeasureListQuery(
    string? Search = null,
    bool? IncludeArchived = null,
    int? Page = null,
    int? PageSize = null);
