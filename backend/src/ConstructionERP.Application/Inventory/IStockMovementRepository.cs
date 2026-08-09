using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

public interface IStockMovementRepository
{
    Task<PagedResult<StockMovementResponse>> SearchAsync(
        StockMovementSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<StockOnHandResponse>> GetOnHandAsync(
        StockSummaryCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<StockValueResponse>> GetValueAsync(
        StockValueCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<StockMovement?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// The single choke point through which quantity — and, once valuation is active, value —
    /// enters the ledger.
    /// </summary>
    /// <param name="costIntents">
    /// What each non-reversal movement is worth, keyed by movement identifier. Ignored entirely
    /// while the system is unvalued. Once it is valued, an inbound movement with no intent is
    /// refused with <c>inventory.missing_unit_cost</c> rather than valued at zero, and an outbound
    /// movement with no intent consumes the pair's moving average. Reversal movements need no
    /// entry: they copy the persisted value of the cost entry they cancel.
    /// </param>
    /// <returns>
    /// The cost entries written, which is empty before the valuation cutover and otherwise holds
    /// exactly one entry per movement (invariant I4b).
    /// </returns>
    Task<IReadOnlyList<StockCostEntry>> PostAsync(
        IReadOnlyCollection<StockMovement> movements,
        IReadOnlyDictionary<Guid, StockCostIntent>? costIntents = null,
        CancellationToken cancellationToken = default);
}
