namespace ConstructionERP.Application.Inventory.Import;

/// <summary>One row of the opening-stock import template, before validation.</summary>
public sealed record OpeningStockImportRow(
    int RowNumber,
    string ProductCode,
    string WarehouseCode,
    string Quantity,
    string UnitCost);

public sealed record OpeningStockImportRowResult(
    int RowNumber,
    string ProductCode,
    string WarehouseCode,
    string Quantity,
    string UnitCost,
    IReadOnlyList<string> Errors);

public sealed record OpeningStockImportPreviewResult(
    DateOnly OpeningDate,
    int RowCount,
    int ErrorCount,
    IReadOnlyList<OpeningStockImportRowResult> Rows);

public sealed record OpeningStockImportCommitResult(
    Guid BatchId,
    bool AlreadyImported,
    Guid? StockDocumentId,
    string? DocumentNumber,
    int LineCount);
