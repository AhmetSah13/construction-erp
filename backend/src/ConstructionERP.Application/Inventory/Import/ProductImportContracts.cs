using ConstructionERP.Application.Inventory;

namespace ConstructionERP.Application.Inventory.Import;

/// <summary>One row of the product import template, before validation.</summary>
public sealed record ProductImportRow(
    int RowNumber,
    string Code,
    string Name,
    string UnitCode,
    string? Barcode);

/// <summary>One row after validation, whether it is destined to preview or commit.</summary>
public sealed record ProductImportRowResult(
    int RowNumber,
    string Code,
    string Name,
    string UnitCode,
    string? Barcode,
    bool AlreadyImported,
    IReadOnlyList<string> Errors);

public sealed record ProductImportPreviewResult(
    int RowCount,
    int NewCount,
    int AlreadyImportedCount,
    int ErrorCount,
    IReadOnlyList<ProductImportRowResult> Rows);

public sealed record ProductImportCommitResult(
    Guid BatchId,
    bool AlreadyImported,
    int CreatedCount,
    int AlreadyImportedCount,
    IReadOnlyList<ProductResponse> CreatedProducts);
