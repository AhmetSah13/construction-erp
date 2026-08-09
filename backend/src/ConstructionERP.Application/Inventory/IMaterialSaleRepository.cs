using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

/// <summary>
/// Persistence for material sales and the stock, value and Finance (receivable/collection)
/// effects they produce (ADR-011 INV-07).
/// </summary>
public interface IMaterialSaleRepository
{
    Task<PagedResult<MaterialSaleResponse>> SearchAsync(
        MaterialSaleSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<MaterialSaleResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<MaterialSale?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<bool> SaleNumberExistsAsync(
        string saleNumber,
        CancellationToken cancellationToken = default);

    Task<bool> HasOpenDraftForCustomerAsync(
        Guid customerPartyId,
        CancellationToken cancellationToken = default);

    Task<bool> HasOpenDraftForProjectAsync(
        Guid projectId,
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

    void Add(MaterialSale sale);

    /// <summary>
    /// Replaces a draft sale's header and lines in one transaction, having first locked the sale
    /// row and re-decided its lifecycle under that lock.
    /// </summary>
    Task SaveUpdateAsync(
        MaterialSale sale,
        MaterialSaleDetails details,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Commits, in one transaction: the valuation-gate check, the outbound stock and value
    /// effects (frozen per line under the ADR-011 residual rule), a posted <c>CustomerReceivable</c>
    /// for the full total, an immediate posted <c>CustomerCollection</c> for the cash portion when
    /// it is greater than zero, and the Draft -&gt; Posted lifecycle change.
    /// </summary>
    /// <exception cref="InventoryOperationException">
    /// The sale is no longer postable, valuation is not active, stock would go negative, or
    /// available value is insufficient for a required line cost.
    /// </exception>
    Task SavePostAsync(
        MaterialSale sale,
        DateTime postedAtUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Restores stock and value, reverses the sale's own collection (if any) and receivable, and
    /// marks the sale reversed, all atomically. Refused while an active posted return still
    /// references this sale, or while a posted collection this sale did not create still targets
    /// its receivable.
    /// </summary>
    Task SaveReversalAsync(
        MaterialSale sale,
        DateTime reversedAtUtc,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
