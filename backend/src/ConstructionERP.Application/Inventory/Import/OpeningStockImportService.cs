using System.Globalization;
using ConstructionERP.Application.Common;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory.Import;

/// <summary>
/// The opening-stock CSV import use case: preview (read-only) and commit (writes through the
/// same <see cref="StockDocumentService"/> manual opening-stock entry uses).
/// </summary>
/// <remarks>
/// <para>
/// Template columns, in order: <c>ProductCode,WarehouseCode,Quantity,UnitCost</c>.
/// <c>WarehouseCode</c> may be blank, which resolves to the fixed default warehouse
/// (<see cref="Warehouse.DefaultId"/>) rather than being inferred from text (ADR-011 section 7).
/// Product and warehouse rows must already exist; this import never creates master data.
/// </para>
/// <para>
/// A whole file becomes exactly one multi-line opening-stock <see cref="StockDocument"/> —
/// the same shape a person entering the same rows by hand in one sitting would produce — created
/// through <see cref="StockDocumentService.CreateAsync"/> and posted through
/// <see cref="StockDocumentService.PostAsync"/>. Commit is all-or-nothing: every row is
/// revalidated against the current database state before the document is created, and the whole
/// file is refused if any row still has an error.
/// </para>
/// <para>
/// Idempotency is at file granularity: the content hash covers the opening date and every row,
/// so re-uploading the exact same file returns the original result without creating a second
/// document. A file that changes even one row is a new import and is not checked against
/// previously imported rows individually — this is a deliberate simplification for the pilot
/// scope (ACTIVE_TASK.md: no general-purpose import framework), documented as a known limit
/// rather than solved with per-row tracking.
/// </para>
/// </remarks>
public sealed class OpeningStockImportService(
    IProductRepository products,
    IUnitOfMeasureRepository unitsOfMeasure,
    IWarehouseRepository warehouses,
    IImportBatchRepository importBatches,
    IStockDocumentRepository stockDocuments,
    StockDocumentService stockDocumentService,
    TimeProvider timeProvider)
{
    private static readonly string[] ExpectedHeader = ["ProductCode", "WarehouseCode", "Quantity", "UnitCost"];

    public async Task<OperationResult<OpeningStockImportPreviewResult>> PreviewAsync(
        string csvContent,
        DateOnly openingDate,
        CancellationToken cancellationToken = default)
    {
        var parsed = ParseRows(csvContent);
        if (parsed.Error is not null)
        {
            return OperationResult.Failure<OpeningStockImportPreviewResult>(parsed.Error);
        }

        var rows = await ValidateRowsAsync(parsed.Rows!, cancellationToken);
        return OperationResult.Success(new OpeningStockImportPreviewResult(
            openingDate, rows.Count, rows.Count(row => row.Errors.Count > 0), rows));
    }

    public async Task<OperationResult<OpeningStockImportCommitResult>> CommitAsync(
        string csvContent,
        string fileName,
        DateOnly openingDate,
        string note,
        CancellationToken cancellationToken = default)
    {
        var parsed = ParseRows(csvContent);
        if (parsed.Error is not null)
        {
            return OperationResult.Failure<OpeningStockImportCommitResult>(parsed.Error);
        }

        var contentHash = ImportContentHash.Of(NormalizedLinesOf(parsed.Rows!, openingDate));
        var existing = await importBatches.FindByContentHashAsync(
            ImportKind.OpeningStock, contentHash, cancellationToken);
        if (existing is not null)
        {
            var existingDocument = existing.StockDocumentId is { } existingId
                ? await stockDocuments.FindResponseAsync(existingId, cancellationToken)
                : null;
            return OperationResult.Success(new OpeningStockImportCommitResult(
                existing.Id, true, existing.StockDocumentId, existingDocument?.DocumentNumber,
                existing.CreatedCount));
        }

        var validated = await ValidateRowsAsync(parsed.Rows!, cancellationToken);
        var errorRows = validated.Where(row => row.Errors.Count > 0).ToList();
        if (errorRows.Count > 0)
        {
            return OperationResult.Failure<OpeningStockImportCommitResult>(ValidationErrorOf(errorRows));
        }

        var lines = new List<StockDocumentLineWriteRequest>(validated.Count);
        foreach (var row in validated)
        {
            var productId = await products.FindIdByCodeAsync(row.ProductCode, cancellationToken);
            var warehouseId = string.IsNullOrEmpty(row.WarehouseCode)
                ? Warehouse.DefaultId
                : await warehouses.FindIdByCodeAsync(row.WarehouseCode, cancellationToken);
            if (productId is null || warehouseId is null)
            {
                // Revalidated a moment ago; only a concurrent archive between preview and commit
                // reaches here.
                return OperationResult.Failure<OpeningStockImportCommitResult>(RaceConflict(row.RowNumber));
            }

            lines.Add(new StockDocumentLineWriteRequest(
                productId,
                warehouseId,
                decimal.Parse(row.Quantity, NumberStyles.Number, CultureInfo.InvariantCulture),
                StockMovementDirection.In,
                decimal.Parse(row.UnitCost, NumberStyles.Number, CultureInfo.InvariantCulture)));
        }

        var request = new StockDocumentWriteRequest(
            openingDate, StockAdjustmentReasonCode.OpeningBalance, note, lines);
        var createResult = await stockDocumentService.CreateAsync(
            StockDocumentType.OpeningStock, request, cancellationToken);
        if (!createResult.Succeeded)
        {
            return OperationResult.Failure<OpeningStockImportCommitResult>(createResult.Error!);
        }

        var postResult = await stockDocumentService.PostAsync(
            createResult.Value.Id, StockDocumentType.OpeningStock, cancellationToken);
        if (!postResult.Succeeded)
        {
            // The draft document created above is left in place, exactly as a manual entry that
            // was saved but not yet posted would be — an operator can post or leave it. No
            // movement was written, so there is no financial-integrity risk to correct.
            return OperationResult.Failure<OpeningStockImportCommitResult>(postResult.Error!);
        }

        var batch = ImportBatch.Create(
            ImportKind.OpeningStock,
            contentHash,
            fileName,
            validated.Count,
            validated.Count,
            0,
            postResult.Value.Id,
            $"{validated.Count} satırlık açılış stoku belgesi '{postResult.Value.DocumentNumber}' " +
            "numarasıyla post edildi.",
            timeProvider.GetUtcNow().UtcDateTime);
        importBatches.Add(batch);
        await importBatches.SaveChangesAsync(cancellationToken);

        return OperationResult.Success(new OpeningStockImportCommitResult(
            batch.Id, false, postResult.Value.Id, postResult.Value.DocumentNumber, validated.Count));
    }

    private async Task<List<OpeningStockImportRowResult>> ValidateRowsAsync(
        IReadOnlyList<OpeningStockImportRow> rows,
        CancellationToken cancellationToken)
    {
        var results = new List<OpeningStockImportRowResult>(rows.Count);

        foreach (var row in rows)
        {
            var errors = new List<string>();
            var productCode = row.ProductCode.Trim();
            var warehouseCode = row.WarehouseCode.Trim();
            var quantityText = row.Quantity.Trim();
            var unitCostText = row.UnitCost.Trim();

            Product? product = null;
            if (productCode.Length == 0)
            {
                errors.Add("Ürün kodu zorunludur.");
            }
            else
            {
                var productId = await products.FindIdByCodeAsync(productCode, cancellationToken);
                if (productId is null)
                {
                    errors.Add($"'{productCode}' kodlu ürün bulunamadı.");
                }
                else
                {
                    product = await products.FindAsync(productId.Value, cancellationToken);
                    if (product is { IsArchived: true })
                    {
                        errors.Add($"'{productCode}' kodlu ürün arşivlenmiş.");
                        product = null;
                    }
                }
            }

            Guid? warehouseId;
            if (warehouseCode.Length == 0)
            {
                warehouseId = Warehouse.DefaultId;
                var defaultWarehouse = await warehouses.FindAsync(Warehouse.DefaultId, cancellationToken);
                if (defaultWarehouse is null or { IsArchived: true })
                {
                    errors.Add("Varsayılan depo bulunamadı veya arşivlenmiş; depo kodu belirtin.");
                }
            }
            else
            {
                warehouseId = await warehouses.FindIdByCodeAsync(warehouseCode, cancellationToken);
                if (warehouseId is null)
                {
                    errors.Add($"'{warehouseCode}' kodlu depo bulunamadı.");
                }
                else
                {
                    var warehouse = await warehouses.FindAsync(warehouseId.Value, cancellationToken);
                    if (warehouse is { IsArchived: true })
                    {
                        errors.Add($"'{warehouseCode}' kodlu depo arşivlenmiş.");
                    }
                }
            }

            if (quantityText.Length == 0)
            {
                errors.Add("Miktar zorunludur.");
            }
            else if (!decimal.TryParse(
                         quantityText, NumberStyles.Number, CultureInfo.InvariantCulture, out var quantity)
                     || quantity <= 0m)
            {
                errors.Add("Miktar pozitif bir sayı olmalıdır.");
            }
            else if (product is not null)
            {
                var unit = await unitsOfMeasure.FindAsync(product.BaseUnitOfMeasureId, cancellationToken);
                if (unit is null || unit.IsArchived)
                {
                    errors.Add("Ürünün temel ölçü birimi bulunamadı veya arşivlenmiş.");
                }
                else
                {
                    try
                    {
                        StockMovement.ValidateQuantity(quantity, unit.QuantityScale);
                    }
                    catch (DomainRuleViolationException)
                    {
                        errors.Add(
                            "Miktar, ölçü biriminin izin verdiği ondalık basamak sayısını aşıyor.");
                    }
                }
            }

            if (unitCostText.Length == 0)
            {
                errors.Add("Birim maliyet zorunludur.");
            }
            else if (!decimal.TryParse(
                         unitCostText, NumberStyles.Number, CultureInfo.InvariantCulture, out var unitCost))
            {
                errors.Add("Birim maliyet geçerli bir sayı değil.");
            }
            else
            {
                try
                {
                    GoodsReceiptLine.ValidateUnitPrice(unitCost);
                }
                catch (DomainRuleViolationException)
                {
                    errors.Add(
                        $"Birim maliyet sıfırdan büyük olmalı ve en fazla "
                        + $"{GoodsReceipt.UnitPriceScale} ondalık basamak içermelidir.");
                }
            }

            results.Add(new OpeningStockImportRowResult(
                row.RowNumber, productCode, warehouseCode, quantityText, unitCostText, errors));
        }

        return results;
    }

    private static ParsedRows ParseRows(string csvContent)
    {
        var parsed = CsvDocument.Parse(csvContent);
        if (!parsed.Succeeded)
        {
            return ParsedRows.Failure(FileError(parsed.Error!));
        }

        var lines = parsed.Rows!;
        var header = lines[0];
        if (header.Count != ExpectedHeader.Length
            || !header.Select(cell => cell.Trim())
                .SequenceEqual(ExpectedHeader, StringComparer.OrdinalIgnoreCase))
        {
            return ParsedRows.Failure(FileError(
                "CSV başlığı beklenen şablonla eşleşmiyor. Beklenen sütunlar: "
                + string.Join(",", ExpectedHeader)));
        }

        var rows = new List<OpeningStockImportRow>(lines.Count - 1);
        for (var i = 1; i < lines.Count; i++)
        {
            var cells = lines[i];
            var rowNumber = i + 1;
            if (cells.Count != ExpectedHeader.Length)
            {
                return ParsedRows.Failure(FileError(
                    $"{rowNumber}. satır {ExpectedHeader.Length} sütun içermiyor."));
            }

            rows.Add(new OpeningStockImportRow(rowNumber, cells[0], cells[1], cells[2], cells[3]));
        }

        if (rows.Count == 0)
        {
            return ParsedRows.Failure(FileError("Dosyada içe aktarılacak veri satırı yok."));
        }

        return ParsedRows.Success(rows);
    }

    private static IEnumerable<string> NormalizedLinesOf(
        IReadOnlyList<OpeningStockImportRow> rows,
        DateOnly openingDate)
    {
        yield return openingDate.ToString("O", CultureInfo.InvariantCulture);
        foreach (var row in rows)
        {
            yield return string.Join(
                '|',
                row.ProductCode.Trim(),
                row.WarehouseCode.Trim(),
                row.Quantity.Trim(),
                row.UnitCost.Trim());
        }
    }

    private static OperationError FileError(string detail) =>
        OperationError.Invalid("file", detail, InventoryErrorCodes.ImportInvalidFile);

    private static OperationError ValidationErrorOf(
        IReadOnlyList<OpeningStockImportRowResult> errorRows) =>
        new(
            OperationErrorKind.Validation,
            "İçe aktarma dosyasında hatalı satırlar var.",
            "Bazı satırlar geçersiz olduğu için açılış stoku belgesi oluşturulmadı. Hataları "
            + "düzeltip dosyayı yeniden yükleyin.",
            errorRows.ToDictionary(
                row => $"row{row.RowNumber}",
                row => row.Errors.ToArray(),
                StringComparer.Ordinal),
            InventoryErrorCodes.ImportRowErrors);

    private static OperationError RaceConflict(int rowNumber) =>
        OperationError.Conflict(
            "İçe aktarma sırasında çakışma oluştu.",
            $"{rowNumber}. satır işlenirken başka bir işlemle çakışma oluştu. Dosyayı tekrar " +
            "yükleyin.",
            InventoryErrorCodes.ImportConflict);

    private sealed class ParsedRows
    {
        private ParsedRows(IReadOnlyList<OpeningStockImportRow>? rows, OperationError? error)
        {
            Rows = rows;
            Error = error;
        }

        public IReadOnlyList<OpeningStockImportRow>? Rows { get; }

        public OperationError? Error { get; }

        public static ParsedRows Success(IReadOnlyList<OpeningStockImportRow> rows) => new(rows, null);

        public static ParsedRows Failure(OperationError error) => new(null, error);
    }
}
