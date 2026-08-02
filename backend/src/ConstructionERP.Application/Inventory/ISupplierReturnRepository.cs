using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

public interface ISupplierReturnRepository
{
    Task<SupplierReturn?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<bool> ReturnNumberExistsAsync(
        string returnNumber,
        CancellationToken cancellationToken = default);

    Task<decimal> SumPostedQuantityForReceiptLineAsync(
        Guid goodsReceiptLineId,
        Guid? excludingReturnId = null,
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

    void Add(SupplierReturn supplierReturn);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
