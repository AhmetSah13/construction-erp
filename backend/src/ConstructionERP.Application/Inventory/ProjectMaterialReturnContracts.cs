using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

public sealed record ProjectMaterialReturnResponse(
    Guid Id,
    string ReturnNumber,
    Guid ProjectMaterialIssueId,
    string ProjectMaterialIssueNumber,
    Guid ProjectId,
    string ProjectCode,
    string ProjectName,
    Guid WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    DateOnly ReturnDate,
    string? Note,
    ProjectMaterialDocumentStatus Status,
    decimal TotalCost,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    DateTime? PostedAtUtc,
    DateTime? ReversedAtUtc,
    IReadOnlyList<ProjectMaterialReturnLineResponse> Lines);

public sealed record ProjectMaterialReturnLineResponse(
    Guid Id,
    Guid ProjectMaterialIssueLineId,
    Guid ProductId,
    string ProductCode,
    string ProductName,
    Guid UnitOfMeasureId,
    string UnitOfMeasureCode,
    int QuantityScale,
    decimal IssuedQuantity,
    decimal AlreadyReturnedQuantity,
    decimal RemainingReturnableQuantity,
    decimal Quantity,
    decimal UnitCost,
    decimal LineTotal);

public sealed record ProjectMaterialReturnWriteRequest(
    Guid? ProjectMaterialIssueId,
    DateOnly? ReturnDate,
    string? Note,
    IReadOnlyList<ProjectMaterialReturnLineWriteRequest>? Lines);

public sealed record ProjectMaterialReturnLineWriteRequest(
    Guid? ProjectMaterialIssueLineId,
    decimal? Quantity);

public sealed record ProjectMaterialReturnListQuery(
    ProjectMaterialDocumentStatus? Status = null,
    Guid? ProjectMaterialIssueId = null,
    Guid? ProjectId = null,
    Guid? WarehouseId = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int? Page = null,
    int? PageSize = null);

public sealed record ProjectMaterialReturnSearchCriteria(
    ProjectMaterialDocumentStatus? Status,
    Guid? ProjectMaterialIssueId,
    Guid? ProjectId,
    Guid? WarehouseId,
    DateOnly? FromDate,
    DateOnly? ToDate,
    Pagination Pagination);
