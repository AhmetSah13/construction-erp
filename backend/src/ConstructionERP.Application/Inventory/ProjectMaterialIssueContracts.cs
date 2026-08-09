using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

public sealed record ProjectMaterialIssueResponse(
    Guid Id,
    string IssueNumber,
    Guid ProjectId,
    string ProjectCode,
    string ProjectName,
    Guid WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    DateOnly IssueDate,
    string? Note,
    ProjectMaterialDocumentStatus Status,
    decimal TotalCost,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    DateTime? PostedAtUtc,
    DateTime? ReversedAtUtc,
    IReadOnlyList<ProjectMaterialIssueLineResponse> Lines);

/// <summary>
/// <paramref name="AlreadyReturnedQuantity"/> and <paramref name="RemainingReturnableQuantity"/>
/// are derived from posted, non-reversed <c>ProjectMaterialReturn</c> lines against this issue
/// line. Advisory for client display; the authoritative check re-derives them under lock when a
/// return actually posts (ADR-011 INV-06 section 7).
/// </summary>
public sealed record ProjectMaterialIssueLineResponse(
    Guid Id,
    Guid ProductId,
    string ProductCode,
    string ProductName,
    Guid UnitOfMeasureId,
    string UnitOfMeasureCode,
    int QuantityScale,
    decimal Quantity,
    decimal? UnitCost,
    decimal? LineCost,
    decimal AlreadyReturnedQuantity,
    decimal RemainingReturnableQuantity);

public sealed record ProjectMaterialIssueWriteRequest(
    Guid? ProjectId,
    Guid? WarehouseId,
    DateOnly? IssueDate,
    string? Note,
    IReadOnlyList<ProjectMaterialIssueLineWriteRequest>? Lines);

public sealed record ProjectMaterialIssueLineWriteRequest(
    Guid? ProductId,
    decimal? Quantity);

public sealed record ProjectMaterialIssueListQuery(
    ProjectMaterialDocumentStatus? Status = null,
    Guid? ProjectId = null,
    Guid? WarehouseId = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int? Page = null,
    int? PageSize = null);

public sealed record ProjectMaterialIssueSearchCriteria(
    ProjectMaterialDocumentStatus? Status,
    Guid? ProjectId,
    Guid? WarehouseId,
    DateOnly? FromDate,
    DateOnly? ToDate,
    Pagination Pagination);
