using ConstructionERP.Application.Inventory;
using ConstructionERP.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace ConstructionERP.Infrastructure.Persistence.Inventory;

/// <summary>
/// The Entity Framework Core implementation of <see cref="IImportBatchRepository"/>.
/// </summary>
internal sealed class ImportBatchRepository(ConstructionErpDbContext dbContext) : IImportBatchRepository
{
    public Task<ImportBatch?> FindByContentHashAsync(
        ImportKind kind,
        string contentHash,
        CancellationToken cancellationToken = default) =>
        dbContext.ImportBatches.AsNoTracking()
            .FirstOrDefaultAsync(
                batch => batch.Kind == kind && batch.ContentHash == contentHash,
                cancellationToken);

    public void Add(ImportBatch batch) => dbContext.ImportBatches.Add(batch);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);
}
