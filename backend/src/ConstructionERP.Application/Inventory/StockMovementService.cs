using ConstructionERP.Application.Common;

namespace ConstructionERP.Application.Inventory;

public sealed class StockMovementService(IStockMovementRepository stockMovements)
{
    public Task<PagedResult<StockMovementResponse>> SearchAsync(
        StockMovementListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        return stockMovements.SearchAsync(
            new StockMovementSearchCriteria(
                query.ProductId,
                query.WarehouseId,
                query.PostedFromUtc,
                query.PostedToUtc,
                Pagination.From(query.Page, query.PageSize)),
            cancellationToken);
    }

    public Task<IReadOnlyList<StockOnHandResponse>> GetOnHandAsync(
        StockSummaryQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        return stockMovements.GetOnHandAsync(
            new StockSummaryCriteria(
                query.ProductId,
                query.WarehouseId,
                query.AsOfUtc,
                query.IncludeZero ?? false),
            cancellationToken);
    }

    public Task<IReadOnlyList<StockValueResponse>> GetValueAsync(
        StockValueQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        return stockMovements.GetValueAsync(
            new StockValueCriteria(
                query.ProductId,
                query.WarehouseId,
                query.AsOfUtc,
                query.IncludeZero ?? false),
            cancellationToken);
    }
}
