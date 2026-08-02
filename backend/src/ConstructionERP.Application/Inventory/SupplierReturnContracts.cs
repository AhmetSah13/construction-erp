using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

public sealed record SupplierReturnResponse(
    Guid Id,
    string ReturnNumber,
    Guid GoodsReceiptId,
    string GoodsReceiptNumber,
    Guid SupplierPartyId,
    string SupplierDisplayName,
    Guid WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    DateOnly ReturnDate,
    string Currency,
    string? ExternalReference,
    string? Note,
    PurchasingDocumentStatus Status,
    decimal TotalAmount,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    DateTime? PostedAtUtc,
    DateTime? ReversedAtUtc,
    IReadOnlyList<SupplierReturnLineResponse> Lines);

/// <summary>
/// <paramref name="AlreadyReturnedQuantity"/> and <paramref name="RemainingReturnableQuantity"/>
/// are derived from posted, non-reversed <c>SupplierReturn</c> lines against the same receipt
/// line, excluding this return itself. They are advisory for client display; the authoritative
/// check re-derives them under lock when the return actually posts (ADR-011 INV-05C).
/// </summary>
public sealed record SupplierReturnLineResponse(
    Guid Id,
    Guid GoodsReceiptLineId,
    Guid ProductId,
    string ProductCode,
    string ProductName,
    Guid UnitOfMeasureId,
    string UnitOfMeasureCode,
    int QuantityScale,
    decimal ReceivedQuantity,
    decimal AlreadyReturnedQuantity,
    decimal RemainingReturnableQuantity,
    decimal Quantity,
    decimal UnitPrice,
    decimal LineTotal);

/// <summary>
/// A return draft. Product, base unit and unit price are inherited from the referenced goods
/// receipt line and are deliberately absent here: the operator enters only a positive quantity.
/// </summary>
public sealed record SupplierReturnWriteRequest(
    Guid? GoodsReceiptId,
    DateOnly? ReturnDate,
    string? ExternalReference,
    string? Note,
    IReadOnlyList<SupplierReturnLineWriteRequest>? Lines);

public sealed record SupplierReturnLineWriteRequest(
    Guid? GoodsReceiptLineId,
    decimal? Quantity);

public sealed record SupplierReturnListQuery(
    PurchasingDocumentStatus? Status = null,
    Guid? GoodsReceiptId = null,
    Guid? SupplierPartyId = null,
    Guid? WarehouseId = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int? Page = null,
    int? PageSize = null);

public sealed record SupplierReturnSearchCriteria(
    PurchasingDocumentStatus? Status,
    Guid? GoodsReceiptId,
    Guid? SupplierPartyId,
    Guid? WarehouseId,
    DateOnly? FromDate,
    DateOnly? ToDate,
    Pagination Pagination);
