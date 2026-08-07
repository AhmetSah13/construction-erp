using ConstructionERP.Application.Common;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory.Import;

/// <summary>
/// The product-catalog CSV import use case: preview (read-only) and commit (writes through the
/// same <see cref="ProductService"/> manual product entry uses).
/// </summary>
/// <remarks>
/// <para>
/// Template columns, in order: <c>Code,Name,UnitCode,Barcode</c>. <c>UnitCode</c> must name an
/// existing, active unit of measure — this package does not create units of measure from a
/// product row (ACTIVE_TASK.md decision gate: master data referenced by an import must already
/// exist). <c>Barcode</c> is optional and may be blank.
/// </para>
/// <para>
/// Commit is all-or-nothing at the validation boundary: every row is revalidated against the
/// current database state immediately before any row is written, and the whole file is refused
/// if any row still has an error. Once writing starts, each row is created through
/// <see cref="ProductService.CreateAsync"/> exactly as a manual entry would be — there is no
/// bypass that writes a product row directly. A genuine mid-batch conflict (a code created by
/// someone else in the instant between validation and this row's write) is the one case that can
/// still leave a prefix of the file committed; that prefix is safe to leave in place because a
/// retry of the same file will see those codes as <see cref="ProductImportRowResult.AlreadyImported"/>
/// and skip them rather than fail or duplicate them.
/// </para>
/// </remarks>
public sealed class ProductImportService(
    IProductRepository products,
    IUnitOfMeasureRepository unitsOfMeasure,
    IImportBatchRepository importBatches,
    ProductService productService,
    TimeProvider timeProvider)
{
    private static readonly string[] ExpectedHeader = ["Code", "Name", "UnitCode", "Barcode"];

    public async Task<OperationResult<ProductImportPreviewResult>> PreviewAsync(
        string csvContent,
        CancellationToken cancellationToken = default)
    {
        var parsed = ParseRows(csvContent);
        if (parsed.Error is not null)
        {
            return OperationResult.Failure<ProductImportPreviewResult>(parsed.Error);
        }

        var rows = await ValidateRowsAsync(parsed.Rows!, cancellationToken);
        return OperationResult.Success(Summarize(rows));
    }

    public async Task<OperationResult<ProductImportCommitResult>> CommitAsync(
        string csvContent,
        string fileName,
        CancellationToken cancellationToken = default)
    {
        var parsed = ParseRows(csvContent);
        if (parsed.Error is not null)
        {
            return OperationResult.Failure<ProductImportCommitResult>(parsed.Error);
        }

        var contentHash = ImportContentHash.Of(NormalizedLinesOf(parsed.Rows!));
        var existing = await importBatches.FindByContentHashAsync(
            ImportKind.ProductCatalog, contentHash, cancellationToken);
        if (existing is not null)
        {
            return OperationResult.Success(new ProductImportCommitResult(
                existing.Id, true, existing.CreatedCount, existing.AlreadyImportedCount, []));
        }

        var validated = await ValidateRowsAsync(parsed.Rows!, cancellationToken);
        var errorRows = validated.Where(row => row.Errors.Count > 0).ToList();
        if (errorRows.Count > 0)
        {
            return OperationResult.Failure<ProductImportCommitResult>(ValidationErrorOf(errorRows));
        }

        var created = new List<ProductResponse>();
        foreach (var row in validated.Where(row => !row.AlreadyImported))
        {
            var unitId = await unitsOfMeasure.FindIdByCodeAsync(row.UnitCode, cancellationToken);
            if (unitId is null)
            {
                // Revalidated a moment ago; only a concurrent archive/delete of the unit between
                // preview and commit reaches here.
                return OperationResult.Failure<ProductImportCommitResult>(RaceConflict(row.RowNumber));
            }

            var request = new ProductWriteRequest(
                row.Code, row.Name, unitId.Value, string.IsNullOrEmpty(row.Barcode) ? null : row.Barcode);
            var result = await productService.CreateAsync(request, cancellationToken);
            if (!result.Succeeded)
            {
                return OperationResult.Failure<ProductImportCommitResult>(RaceConflict(row.RowNumber));
            }

            created.Add(result.Value);
        }

        var alreadyImportedCount = validated.Count(row => row.AlreadyImported);
        var batch = ImportBatch.Create(
            ImportKind.ProductCatalog,
            contentHash,
            fileName,
            validated.Count,
            created.Count,
            alreadyImportedCount,
            null,
            $"{created.Count} yeni ürün oluşturuldu, {alreadyImportedCount} ürün zaten mevcuttu.",
            timeProvider.GetUtcNow().UtcDateTime);
        importBatches.Add(batch);
        await importBatches.SaveChangesAsync(cancellationToken);

        return OperationResult.Success(
            new ProductImportCommitResult(batch.Id, false, created.Count, alreadyImportedCount, created));
    }

    private async Task<List<ProductImportRowResult>> ValidateRowsAsync(
        IReadOnlyList<ProductImportRow> rows,
        CancellationToken cancellationToken)
    {
        var results = new List<ProductImportRowResult>(rows.Count);
        var codesSeenInFile = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in rows)
        {
            var errors = new List<string>();
            var code = row.Code.Trim();
            var name = row.Name.Trim();
            var unitCode = row.UnitCode.Trim();
            var barcode = string.IsNullOrWhiteSpace(row.Barcode) ? null : row.Barcode.Trim();
            var alreadyImported = false;

            if (code.Length == 0)
            {
                errors.Add("Ürün kodu zorunludur.");
            }
            else if (code.Length > Product.CodeMaxLength)
            {
                errors.Add($"Ürün kodu en fazla {Product.CodeMaxLength} karakter olabilir.");
            }
            else if (!codesSeenInFile.Add(code))
            {
                errors.Add("Bu ürün kodu dosya içinde birden fazla kez geçiyor.");
            }
            else if (await products.CodeExistsAsync(code, null, cancellationToken))
            {
                alreadyImported = true;
            }

            if (name.Length == 0)
            {
                errors.Add("Ürün adı zorunludur.");
            }
            else if (name.Length > Product.NameMaxLength)
            {
                errors.Add($"Ürün adı en fazla {Product.NameMaxLength} karakter olabilir.");
            }

            if (unitCode.Length == 0)
            {
                errors.Add("Ölçü birimi kodu zorunludur.");
            }
            else
            {
                var unitId = await unitsOfMeasure.FindIdByCodeAsync(unitCode, cancellationToken);
                if (unitId is null)
                {
                    errors.Add($"'{unitCode}' kodlu ölçü birimi bulunamadı.");
                }
                else
                {
                    var unit = await unitsOfMeasure.FindAsync(unitId.Value, cancellationToken);
                    if (unit is { IsArchived: true })
                    {
                        errors.Add($"'{unitCode}' kodlu ölçü birimi arşivlenmiş.");
                    }
                }
            }

            if (barcode is { Length: > 0 } && barcode.Length > Product.BarcodeMaxLength)
            {
                errors.Add($"Barkod en fazla {Product.BarcodeMaxLength} karakter olabilir.");
            }

            results.Add(new ProductImportRowResult(
                row.RowNumber, code, name, unitCode, barcode, alreadyImported, errors));
        }

        return results;
    }

    private static ProductImportPreviewResult Summarize(List<ProductImportRowResult> rows) =>
        new(
            rows.Count,
            rows.Count(row => row.Errors.Count == 0 && !row.AlreadyImported),
            rows.Count(row => row.AlreadyImported),
            rows.Count(row => row.Errors.Count > 0),
            rows);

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

        var rows = new List<ProductImportRow>(lines.Count - 1);
        for (var i = 1; i < lines.Count; i++)
        {
            var cells = lines[i];
            var rowNumber = i + 1; // 1-based, header is row 1
            if (cells.Count != ExpectedHeader.Length)
            {
                return ParsedRows.Failure(FileError(
                    $"{rowNumber}. satır {ExpectedHeader.Length} sütun içermiyor."));
            }

            rows.Add(new ProductImportRow(rowNumber, cells[0], cells[1], cells[2], cells[3]));
        }

        if (rows.Count == 0)
        {
            return ParsedRows.Failure(FileError("Dosyada içe aktarılacak veri satırı yok."));
        }

        return ParsedRows.Success(rows);
    }

    private static IEnumerable<string> NormalizedLinesOf(IReadOnlyList<ProductImportRow> rows) =>
        rows.Select(row =>
            string.Join(
                '|',
                row.Code.Trim(),
                row.Name.Trim(),
                row.UnitCode.Trim(),
                (row.Barcode ?? string.Empty).Trim()));

    private static OperationError FileError(string detail) =>
        OperationError.Invalid("file", detail, InventoryErrorCodes.ImportInvalidFile);

    private static OperationError ValidationErrorOf(IReadOnlyList<ProductImportRowResult> errorRows) =>
        new(
            OperationErrorKind.Validation,
            "İçe aktarma dosyasında hatalı satırlar var.",
            "Bazı satırlar geçersiz olduğu için hiçbir ürün oluşturulmadı. Hataları düzeltip "
            + "dosyayı yeniden yükleyin.",
            errorRows.ToDictionary(
                row => $"row{row.RowNumber}",
                row => row.Errors.ToArray(),
                StringComparer.Ordinal),
            InventoryErrorCodes.ImportRowErrors);

    private static OperationError RaceConflict(int rowNumber) =>
        OperationError.Conflict(
            "İçe aktarma sırasında çakışma oluştu.",
            $"{rowNumber}. satır işlenirken başka bir işlemle çakışma oluştu. Zaten işlenen "
            + "satırlar yeniden yüklemede güvenle atlanır; dosyayı tekrar yükleyin.",
            InventoryErrorCodes.ImportConflict);

    private sealed class ParsedRows
    {
        private ParsedRows(IReadOnlyList<ProductImportRow>? rows, OperationError? error)
        {
            Rows = rows;
            Error = error;
        }

        public IReadOnlyList<ProductImportRow>? Rows { get; }

        public OperationError? Error { get; }

        public static ParsedRows Success(IReadOnlyList<ProductImportRow> rows) => new(rows, null);

        public static ParsedRows Failure(OperationError error) => new(null, error);
    }
}
