using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

public sealed record StockDocumentResponse(
    Guid Id,
    string DocumentNumber,
    StockDocumentType Type,
    DateOnly DocumentDate,
    StockAdjustmentReasonCode ReasonCode,
    string Note,
    StockDocumentStatus Status,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    DateTime? PostedAtUtc,
    DateTime? ReversedAtUtc,
    IReadOnlyList<StockDocumentLineResponse> Lines);

public sealed record StockDocumentLineResponse(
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
    decimal Quantity,
    StockMovementDirection Direction,
    decimal? UnitCost);

public sealed record StockDocumentWriteRequest(
    DateOnly? DocumentDate,
    StockAdjustmentReasonCode? ReasonCode,
    string? Note,
    IReadOnlyList<StockDocumentLineWriteRequest>? Lines);

public sealed record StockDocumentLineWriteRequest(
    Guid? ProductId,
    Guid? WarehouseId,
    decimal? Quantity,
    StockMovementDirection? Direction,
    decimal? UnitCost = null);

public sealed record StockDocumentListQuery(
    StockDocumentStatus? Status = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int? Page = null,
    int? PageSize = null);

public sealed record StockDocumentSearchCriteria(
    StockDocumentType Type,
    StockDocumentStatus? Status,
    DateOnly? FromDate,
    DateOnly? ToDate,
    Pagination Pagination);
