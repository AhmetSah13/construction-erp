using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

public sealed record MaterialSaleResponse(
    Guid Id,
    string SaleNumber,
    Guid CustomerPartyId,
    string CustomerName,
    Guid? ProjectId,
    string? ProjectCode,
    string? ProjectName,
    Guid WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    DateOnly SaleDate,
    string? ExternalReference,
    string? Note,
    SalesDocumentStatus Status,
    decimal TotalAmount,
    decimal CashAmount,
    decimal CreditAmount,
    Guid? FinancialAccountId,
    string? FinancialAccountName,
    decimal TotalCost,
    Guid? CustomerReceivableId,
    Guid? CustomerCollectionId,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    DateTime? PostedAtUtc,
    DateTime? ReversedAtUtc,
    IReadOnlyList<MaterialSaleLineResponse> Lines);

/// <summary>
/// <paramref name="AlreadyReturnedQuantity"/> and <paramref name="RemainingReturnableQuantity"/>
/// are derived from posted, non-reversed <c>CustomerReturn</c> lines against this sale line.
/// Advisory for client display; the authoritative check re-derives them under lock when a return
/// actually posts (ADR-011 INV-07).
/// </summary>
public sealed record MaterialSaleLineResponse(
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
    decimal? UnitCost,
    decimal? LineCost,
    decimal AlreadyReturnedQuantity,
    decimal RemainingReturnableQuantity);

public sealed record MaterialSaleWriteRequest(
    Guid? CustomerPartyId,
    Guid? ProjectId,
    Guid? WarehouseId,
    DateOnly? SaleDate,
    string? ExternalReference,
    string? Note,
    decimal? CashAmount,
    Guid? FinancialAccountId,
    IReadOnlyList<MaterialSaleLineWriteRequest>? Lines);

public sealed record MaterialSaleLineWriteRequest(
    Guid? ProductId,
    decimal? Quantity,
    decimal? UnitPrice);

public sealed record MaterialSaleListQuery(
    SalesDocumentStatus? Status = null,
    Guid? CustomerPartyId = null,
    Guid? ProjectId = null,
    Guid? WarehouseId = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int? Page = null,
    int? PageSize = null);

public sealed record MaterialSaleSearchCriteria(
    SalesDocumentStatus? Status,
    Guid? CustomerPartyId,
    Guid? ProjectId,
    Guid? WarehouseId,
    DateOnly? FromDate,
    DateOnly? ToDate,
    Pagination Pagination);
