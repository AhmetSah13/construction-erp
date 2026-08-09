using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

public sealed record CustomerReturnResponse(
    Guid Id,
    string ReturnNumber,
    Guid MaterialSaleId,
    string SaleNumber,
    Guid CustomerPartyId,
    string CustomerName,
    Guid WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    DateOnly ReturnDate,
    string? Note,
    SalesDocumentStatus Status,
    decimal CreditedTotal,
    decimal CreditedCostTotal,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    DateTime? PostedAtUtc,
    DateTime? ReversedAtUtc,
    IReadOnlyList<CustomerReturnLineResponse> Lines);

public sealed record CustomerReturnLineResponse(
    Guid Id,
    Guid MaterialSaleLineId,
    Guid ProductId,
    string ProductCode,
    string ProductName,
    Guid UnitOfMeasureId,
    string UnitOfMeasureCode,
    int QuantityScale,
    decimal SoldQuantity,
    decimal AlreadyReturnedQuantity,
    decimal RemainingReturnableQuantity,
    decimal Quantity,
    decimal UnitPrice,
    decimal UnitCost,
    decimal? CreditedAmount,
    decimal? CreditedCost);

public sealed record CustomerReturnWriteRequest(
    Guid? MaterialSaleId,
    DateOnly? ReturnDate,
    string? Note,
    IReadOnlyList<CustomerReturnLineWriteRequest>? Lines);

public sealed record CustomerReturnLineWriteRequest(
    Guid? MaterialSaleLineId,
    decimal? Quantity);

public sealed record CustomerReturnListQuery(
    SalesDocumentStatus? Status = null,
    Guid? MaterialSaleId = null,
    Guid? CustomerPartyId = null,
    Guid? WarehouseId = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int? Page = null,
    int? PageSize = null);

public sealed record CustomerReturnSearchCriteria(
    SalesDocumentStatus? Status,
    Guid? MaterialSaleId,
    Guid? CustomerPartyId,
    Guid? WarehouseId,
    DateOnly? FromDate,
    DateOnly? ToDate,
    Pagination Pagination);
