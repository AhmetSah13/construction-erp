using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

public interface IGoodsReceiptRepository
{
    Task<PagedResult<GoodsReceiptResponse>> SearchAsync(
        GoodsReceiptSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<GoodsReceiptResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default);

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

    Task SavePostAsync(
        GoodsReceipt receipt,
        DateTime postedAtUtc,
        CancellationToken cancellationToken = default);

    Task SaveReversalAsync(
        GoodsReceipt receipt,
        DateTime reversedAtUtc,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
