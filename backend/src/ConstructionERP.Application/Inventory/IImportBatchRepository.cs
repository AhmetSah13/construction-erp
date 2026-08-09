using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

/// <summary>
/// How the import commit use cases reach storage for their idempotency/audit record.
/// </summary>
public interface IImportBatchRepository
{
    /// <summary>
    /// Finds a previously committed batch with the same content, so a repeat upload can be
    /// recognised instead of reapplied.
    /// </summary>
    Task<ImportBatch?> FindByContentHashAsync(
        ImportKind kind,
        string contentHash,
        CancellationToken cancellationToken = default);

    void Add(ImportBatch batch);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
