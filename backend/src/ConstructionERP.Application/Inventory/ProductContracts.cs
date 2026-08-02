namespace ConstructionERP.Application.Inventory;

/// <summary>A product as returned by every product endpoint, in lists and singly.</summary>
/// <param name="BaseUnitOfMeasureCode">
/// Denormalised for display only, resolved by the query. It is never stored on the product.
/// </param>
public sealed record ProductResponse(
    Guid Id,
    string Code,
    string Name,
    Guid BaseUnitOfMeasureId,
    string? BaseUnitOfMeasureCode,
    string? Barcode,
    bool IsArchived,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

/// <summary>
/// The body of <c>POST /api/inventory/products</c> and <c>PUT /api/inventory/products/{id}</c>.
/// </summary>
/// <remarks>
/// One type for both, because <c>PUT</c> replaces the record in full and the two bodies must
/// satisfy the same rules.
/// </remarks>
public sealed record ProductWriteRequest(
    string? Code,
    string? Name,
    Guid? BaseUnitOfMeasureId,
    string? Barcode = null);

/// <summary>The query string of <c>GET /api/inventory/products</c>.</summary>
public sealed record ProductListQuery(
    string? Search = null,
    Guid? BaseUnitOfMeasureId = null,
    bool? IncludeArchived = null,
    int? Page = null,
    int? PageSize = null);
