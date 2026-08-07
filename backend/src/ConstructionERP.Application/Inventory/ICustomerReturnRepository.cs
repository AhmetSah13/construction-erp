using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

/// <summary>
/// Persistence for customer returns and the stock, value and receivable-credit effects they
/// produce (ADR-011 INV-07).
/// </summary>
public interface ICustomerReturnRepository
{
    Task<PagedResult<CustomerReturnResponse>> SearchAsync(
        CustomerReturnSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<CustomerReturnResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<CustomerReturn?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<bool> ReturnNumberExistsAsync(
        string returnNumber,
        CancellationToken cancellationToken = default);

    Task<decimal> SumPostedQuantityForSaleLineAsync(
        Guid materialSaleLineId,
        Guid? excludingReturnId = null,
        CancellationToken cancellationToken = default);

    Task<bool> HasOpenDraftForCustomerAsync(
        Guid customerPartyId,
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

    void Add(CustomerReturn customerReturn);

    Task SaveUpdateAsync(
        CustomerReturn customerReturn,
        MaterialSale sourceSale,
        CustomerReturnDetails details,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Commits, in one transaction: the sale-line residual receivable-credit allocation capped at
    /// the sale's outstanding receivable, the inbound stock and value effects at the frozen sale
    /// cost, the receivable credit Finance movement, and the Draft -&gt; Posted lifecycle change.
    /// </summary>
    /// <exception cref="InventoryOperationException">
    /// The return is no longer postable, the sale is not posted, the return quantity exceeds what
    /// remains returnable, or the credit would exceed the sale's outstanding receivable.
    /// </exception>
    Task SavePostAsync(
        CustomerReturn customerReturn,
        DateTime postedAtUtc,
        CancellationToken cancellationToken = default);

    Task SaveReversalAsync(
        CustomerReturn customerReturn,
        DateTime reversedAtUtc,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
