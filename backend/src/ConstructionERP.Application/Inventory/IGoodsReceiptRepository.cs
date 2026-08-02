using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

public interface IGoodsReceiptRepository
{
    Task<GoodsReceipt?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<bool> ReceiptNumberExistsAsync(
        string receiptNumber,
        CancellationToken cancellationToken = default);

    Task<bool> HasOpenDraftForSupplierAsync(
        Guid supplierPartyId,
        CancellationToken cancellationToken = default);

    Task<bool> HasOpenDraftForProductAsync(
        Guid productId,
        CancellationToken cancellationToken = default);

    Task<bool> HasOpenDraftForUnitOfMeasureAsync(
        Guid unitOfMeasureId,
        CancellationToken cancellationToken = default);

    Task<bool> HasOpenDraftForWarehouseAsync(
        Guid warehouseId,
        CancellationToken cancellationToken = default);

    void Add(GoodsReceipt receipt);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
