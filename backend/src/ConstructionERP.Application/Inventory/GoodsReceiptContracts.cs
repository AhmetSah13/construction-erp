using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

public sealed record GoodsReceiptResponse(
    Guid Id,
    string ReceiptNumber,
    Guid SupplierPartyId,
    string SupplierDisplayName,
    Guid WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    DateOnly ReceiptDate,
    string Currency,
    string? ExternalInvoiceNumber,
    string? ExternalDispatchNumber,
    string? ExternalOrderReference,
    string? Note,
    PurchasingDocumentStatus Status,
    decimal TotalAmount,
    Guid? ExpenseId,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    DateTime? PostedAtUtc,
    DateTime? ReversedAtUtc,
    IReadOnlyList<GoodsReceiptLineResponse> Lines);

/// <summary>
/// <paramref name="AlreadyReturnedQuantity"/> and <paramref name="RemainingReturnableQuantity"/>
/// are derived from posted, non-reversed <c>SupplierReturn</c> lines against this receipt line.
/// They are advisory for client display; the authoritative check re-derives them under lock when
/// a return actually posts (ADR-011 INV-05C).
/// </summary>
public sealed record GoodsReceiptLineResponse(
    Guid Id,
    Guid ProductId,
    string ProductCode,
    string ProductName,
    Guid UnitOfMeasureId,
    string UnitOfMeasureCode,
    int QuantityScale,
    decimal Quantity,
    decimal UnitPrice,
    decimal LineTotal,
    decimal AlreadyReturnedQuantity,
    decimal RemainingReturnableQuantity);

public sealed record GoodsReceiptWriteRequest(
    Guid? SupplierPartyId,
    Guid? WarehouseId,
    DateOnly? ReceiptDate,
    string? Currency,
    string? ExternalInvoiceNumber,
    string? ExternalDispatchNumber,
    string? ExternalOrderReference,
    string? Note,
    IReadOnlyList<GoodsReceiptLineWriteRequest>? Lines);

public sealed record GoodsReceiptLineWriteRequest(
    Guid? ProductId,
    decimal? Quantity,
    decimal? UnitPrice);

public sealed record GoodsReceiptListQuery(
    PurchasingDocumentStatus? Status = null,
    Guid? SupplierPartyId = null,
    Guid? WarehouseId = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int? Page = null,
    int? PageSize = null);

public sealed record GoodsReceiptSearchCriteria(
    PurchasingDocumentStatus? Status,
    Guid? SupplierPartyId,
    Guid? WarehouseId,
    DateOnly? FromDate,
    DateOnly? ToDate,
    Pagination Pagination);
