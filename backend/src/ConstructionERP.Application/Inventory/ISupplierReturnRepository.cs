using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

/// <summary>
/// Persistence for supplier returns and the stock and payable effects they produce.
/// </summary>
/// <remarks>
/// Posting locks the draft return, its source goods receipt and the referenced receipt lines in
/// stable identifier order, then the receipt-owned expense, and only then takes the ADR-011
/// stock locks. Goods-receipt reversal takes the receipt and expense locks in the same order, so
/// the two paths serialize instead of deadlocking.
/// </remarks>
public interface ISupplierReturnRepository
{
    Task<PagedResult<SupplierReturnResponse>> SearchAsync(
        SupplierReturnSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<SupplierReturnResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<SupplierReturn?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<bool> ReturnNumberExistsAsync(
        string returnNumber,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Cumulative quantity already returned against one goods receipt line by posted returns.
    /// Advisory outside the posting transaction; the authoritative check runs under lock.
    /// </summary>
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

    /// <summary>
    /// Replaces a draft return's header and lines in one transaction, having first locked the
    /// return row and re-decided its lifecycle under that lock.
    /// </summary>
    /// <exception cref="InventoryOperationException">
    /// The return stopped being a draft before the lock was granted — a concurrent post won.
    /// </exception>
    Task SaveUpdateAsync(
        SupplierReturn supplierReturn,
        GoodsReceipt sourceReceipt,
        SupplierReturnDetails details,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Commits, in one transaction, the outbound stock movements, the payable credit against the
    /// receipt-owned expense and the Draft → Posted lifecycle change.
    /// </summary>
    /// <exception cref="InventoryOperationException">
    /// The return is no longer postable, a line exceeds its remaining returnable quantity, the
    /// receipt liability is too small, or stock would go negative.
    /// </exception>
    Task SavePostAsync(
        SupplierReturn supplierReturn,
        DateTime postedAtUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Restores stock and the receipt liability atomically and marks the return reversed.
    /// </summary>
    Task SaveReversalAsync(
        SupplierReturn supplierReturn,
        DateTime reversedAtUtc,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
