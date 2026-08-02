using ConstructionERP.Application.Inventory;
using ConstructionERP.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace ConstructionERP.Infrastructure.Persistence.Inventory;

internal sealed class SupplierReturnRepository(ConstructionErpDbContext dbContext)
    : ISupplierReturnRepository
{
    public Task<SupplierReturn?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        dbContext.SupplierReturns
            .Include(supplierReturn => supplierReturn.Lines)
            .FirstOrDefaultAsync(supplierReturn => supplierReturn.Id == id, cancellationToken);

    public Task<bool> ReturnNumberExistsAsync(
        string returnNumber,
        CancellationToken cancellationToken = default) =>
        dbContext.SupplierReturns.AnyAsync(
            supplierReturn => supplierReturn.ReturnNumber == returnNumber,
            cancellationToken);

    public async Task<decimal> SumPostedQuantityForReceiptLineAsync(
        Guid goodsReceiptLineId,
        Guid? excludingReturnId = null,
        CancellationToken cancellationToken = default) =>
        await dbContext.SupplierReturns.AsNoTracking()
            .Where(supplierReturn => supplierReturn.Status == PurchasingDocumentStatus.Posted
                                     && (excludingReturnId == null
                                         || supplierReturn.Id != excludingReturnId))
            .SelectMany(supplierReturn => supplierReturn.Lines)
            .Where(line => line.GoodsReceiptLineId == goodsReceiptLineId)
            .SumAsync(line => line.Quantity, cancellationToken);

    public Task<bool> HasOpenDraftForSupplierAsync(
        Guid supplierPartyId,
        CancellationToken cancellationToken = default) =>
        dbContext.SupplierReturns.AsNoTracking().AnyAsync(
            supplierReturn => supplierReturn.Status == PurchasingDocumentStatus.Draft
                              && supplierReturn.SupplierPartyId == supplierPartyId,
            cancellationToken);

    public Task<bool> HasOpenDraftForProductAsync(
        Guid productId,
        CancellationToken cancellationToken = default) =>
        DraftLines().AnyAsync(line => line.ProductId == productId, cancellationToken);

    public Task<bool> HasOpenDraftForUnitOfMeasureAsync(
        Guid unitOfMeasureId,
        CancellationToken cancellationToken = default) =>
        DraftLines().AnyAsync(
            line => line.UnitOfMeasureId == unitOfMeasureId,
            cancellationToken);

    public Task<bool> HasOpenDraftForWarehouseAsync(
        Guid warehouseId,
        CancellationToken cancellationToken = default) =>
        dbContext.SupplierReturns.AsNoTracking().AnyAsync(
            supplierReturn => supplierReturn.Status == PurchasingDocumentStatus.Draft
                              && supplierReturn.WarehouseId == warehouseId,
            cancellationToken);

    public void Add(SupplierReturn supplierReturn) =>
        dbContext.SupplierReturns.Add(supplierReturn);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);

    private IQueryable<SupplierReturnLine> DraftLines() =>
        dbContext.SupplierReturns.AsNoTracking()
            .Where(supplierReturn => supplierReturn.Status == PurchasingDocumentStatus.Draft)
            .SelectMany(supplierReturn => supplierReturn.Lines);
}
