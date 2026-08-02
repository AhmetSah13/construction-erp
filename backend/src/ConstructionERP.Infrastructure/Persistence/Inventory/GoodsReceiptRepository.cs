using ConstructionERP.Application.Inventory;
using ConstructionERP.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace ConstructionERP.Infrastructure.Persistence.Inventory;

internal sealed class GoodsReceiptRepository(ConstructionErpDbContext dbContext)
    : IGoodsReceiptRepository
{
    public Task<GoodsReceipt?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        dbContext.GoodsReceipts
            .Include(receipt => receipt.Lines)
            .FirstOrDefaultAsync(receipt => receipt.Id == id, cancellationToken);

    public Task<bool> ReceiptNumberExistsAsync(
        string receiptNumber,
        CancellationToken cancellationToken = default) =>
        dbContext.GoodsReceipts.AnyAsync(
            receipt => receipt.ReceiptNumber == receiptNumber,
            cancellationToken);

    public Task<bool> HasOpenDraftForSupplierAsync(
        Guid supplierPartyId,
        CancellationToken cancellationToken = default) =>
        dbContext.GoodsReceipts.AsNoTracking().AnyAsync(
            receipt => receipt.Status == PurchasingDocumentStatus.Draft
                       && receipt.SupplierPartyId == supplierPartyId,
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
        dbContext.GoodsReceipts.AsNoTracking().AnyAsync(
            receipt => receipt.Status == PurchasingDocumentStatus.Draft
                       && receipt.WarehouseId == warehouseId,
            cancellationToken);

    public void Add(GoodsReceipt receipt) => dbContext.GoodsReceipts.Add(receipt);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);

    private IQueryable<GoodsReceiptLine> DraftLines() =>
        dbContext.GoodsReceipts.AsNoTracking()
            .Where(receipt => receipt.Status == PurchasingDocumentStatus.Draft)
            .SelectMany(receipt => receipt.Lines);
}
