using ConstructionERP.Domain.Common;

namespace ConstructionERP.Domain.Inventory;

/// <summary>
/// What a CSV file import produced, kept so a repeat upload of the same file can be recognised
/// as already handled instead of being reapplied (ACTIVE_TASK.md INV-08: "a repeat upload must
/// not duplicate committed rows").
/// </summary>
/// <remarks>
/// This is a bookkeeping record, not a financial or stock-quantity fact: it never itself writes
/// a product, unit, warehouse or stock movement. Those are always written by the same
/// authoritative services manual entry uses (<c>ProductService</c>, <c>StockDocumentService</c>);
/// this row only remembers that a given file content was already run through them, and how many
/// rows it produced, so the commit endpoint can answer "already imported" instead of importing
/// the same rows twice. Append-only: an import batch is never updated or deleted once written.
/// </remarks>
public sealed class ImportBatch
{
    public const int ContentHashLength = 64;
    public const int FileNameMaxLength = 260;
    public const int ResultSummaryMaxLength = 500;

    /// <summary>Materialisation constructor for Entity Framework Core only.</summary>
    private ImportBatch()
    {
        ContentHash = string.Empty;
        FileName = string.Empty;
        ResultSummary = string.Empty;
    }

    private ImportBatch(
        Guid id,
        ImportKind kind,
        string contentHash,
        string fileName,
        int rowCount,
        int createdCount,
        int alreadyImportedCount,
        Guid? stockDocumentId,
        string resultSummary,
        DateTime utcNow)
    {
        if (contentHash.Length != ContentHashLength)
        {
            throw new DomainRuleViolationException(
                $"A content hash must be {ContentHashLength} characters long.");
        }

        Id = id;
        Kind = kind;
        ContentHash = contentHash;
        FileName = TextField.Required(fileName, FileNameMaxLength, "FileName");
        RowCount = rowCount;
        CreatedCount = createdCount;
        AlreadyImportedCount = alreadyImportedCount;
        StockDocumentId = stockDocumentId;
        ResultSummary = TextField.Required(resultSummary, ResultSummaryMaxLength, "ResultSummary");
        CreatedAtUtc = utcNow;
    }

    public Guid Id { get; private set; }

    public ImportKind Kind { get; private set; }

    /// <summary>
    /// SHA-256 of the parsed, normalised rows (plus the opening date for opening-stock imports),
    /// not of the raw file bytes, so that whitespace or line-ending differences in a re-saved
    /// copy of the same data still resolve to the same identity.
    /// </summary>
    public string ContentHash { get; private set; }

    public string FileName { get; private set; }

    public int RowCount { get; private set; }

    public int CreatedCount { get; private set; }

    public int AlreadyImportedCount { get; private set; }

    /// <summary>Set only for a <see cref="ImportKind.OpeningStock"/> batch.</summary>
    public Guid? StockDocumentId { get; private set; }

    public string ResultSummary { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public static ImportBatch Create(
        ImportKind kind,
        string contentHash,
        string fileName,
        int rowCount,
        int createdCount,
        int alreadyImportedCount,
        Guid? stockDocumentId,
        string resultSummary,
        DateTime utcNow) =>
        new(
            Guid.CreateVersion7(),
            kind,
            contentHash,
            fileName,
            rowCount,
            createdCount,
            alreadyImportedCount,
            stockDocumentId,
            resultSummary,
            utcNow);
}

public enum ImportKind
{
    ProductCatalog,
    OpeningStock,
}
