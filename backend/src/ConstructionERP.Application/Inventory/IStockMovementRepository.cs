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

    Task<StockMovement?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    Task PostAsync(
        IReadOnlyCollection<StockMovement> movements,
        CancellationToken cancellationToken = default);
}
