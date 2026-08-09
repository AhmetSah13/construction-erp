using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

public sealed record StockMovementResponse(
    Guid Id,
    Guid ProductId,
    string ProductCode,
    string ProductName,
    Guid UnitOfMeasureId,
    string UnitOfMeasureCode,
    Guid WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    decimal SignedQuantity,
    StockMovementKind Kind,
    StockMovementSourceType SourceType,
    Guid SourceDocumentId,
    Guid SourceLineId,
    StockMovementSourceLeg SourceLeg,
    DateOnly DocumentDate,
    DateTime PostedAtUtc,
    Guid? ReversalOfStockMovementId);

public sealed record StockOnHandResponse(
    Guid ProductId,
    string ProductCode,
    string ProductName,
    Guid UnitOfMeasureId,
    string UnitOfMeasureCode,
    int QuantityScale,
    Guid WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    decimal OnHandQuantity);

public sealed record StockMovementListQuery(
    Guid? ProductId = null,
    Guid? WarehouseId = null,
    DateTime? PostedFromUtc = null,
    DateTime? PostedToUtc = null,
    int? Page = null,
    int? PageSize = null);

public sealed record StockSummaryQuery(
    Guid? ProductId = null,
    Guid? WarehouseId = null,
    DateTime? AsOfUtc = null,
    bool? IncludeZero = null);

public sealed record StockMovementSearchCriteria(
    Guid? ProductId,
    Guid? WarehouseId,
    DateTime? PostedFromUtc,
    DateTime? PostedToUtc,
    Pagination Pagination);

public sealed record StockSummaryCriteria(
    Guid? ProductId,
    Guid? WarehouseId,
    DateTime? AsOfUtc,
    bool IncludeZero);
