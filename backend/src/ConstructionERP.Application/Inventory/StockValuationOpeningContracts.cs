using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

public sealed record StockValuationOpeningResponse(
    Guid Id,
    string DocumentNumber,
    DateOnly DocumentDate,
    string Currency,
    string? Note,
    StockDocumentStatus Status,
    decimal TotalValue,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    DateTime? PostedAtUtc,
    DateTime? ReversedAtUtc,
    IReadOnlyList<StockValuationOpeningLineResponse> Lines);

public sealed record StockValuationOpeningLineResponse(
    Guid Id,
    Guid ProductId,
    string ProductCode,
    string ProductName,
    Guid UnitOfMeasureId,
    string UnitOfMeasureCode,
    int QuantityScale,
    Guid WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    decimal OpeningUnitCost,
    decimal? ValuedQuantity,
    decimal? Value);

public sealed record StockValuationOpeningWriteRequest(
    DateOnly? DocumentDate,
    string? Note,
    IReadOnlyList<StockValuationOpeningLineWriteRequest>? Lines);

public sealed record StockValuationOpeningLineWriteRequest(
    Guid? ProductId,
    Guid? WarehouseId,
    decimal? OpeningUnitCost);

/// <summary>
/// Whether the system is valued, and from when.
/// </summary>
/// <remarks>
/// The cutover instant is derived from the active Posted document rather than stored, so this is
/// a projection of the ledger and not a mutable global state row.
/// </remarks>
public sealed record StockValuationStatusResponse(
    bool IsActivated,
    Guid? ActiveOpeningId,
    string? ActiveOpeningNumber,
    DateTime? CutoverAtUtc);

/// <summary>
/// One pair that a valuation opening must cover, with the quantity currently on hand and a unit
/// cost the UI may prefill from the last purchase for the operator to confirm.
/// </summary>
/// <remarks>
/// The suggestion is advisory display data. It never becomes a posted cost unless a human submits
/// it, and the authoritative coverage decision is taken again under the exclusive lock at post
/// time.
/// </remarks>
public sealed record StockValuationCoverageResponse(
    Guid ProductId,
    string ProductCode,
    string ProductName,
    Guid UnitOfMeasureId,
    string UnitOfMeasureCode,
    int QuantityScale,
    Guid WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    decimal OnHandQuantity,
    decimal? SuggestedUnitCost);

public sealed record StockValuationOpeningListQuery(
    StockDocumentStatus? Status = null,
    int? Page = null,
    int? PageSize = null);

public sealed record StockValuationOpeningSearchCriteria(
    StockDocumentStatus? Status,
    Pagination Pagination);
