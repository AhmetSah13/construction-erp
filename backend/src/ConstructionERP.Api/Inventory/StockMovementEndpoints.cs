using ConstructionERP.Application.Inventory;
using ConstructionERP.Application.Security;

namespace ConstructionERP.Api.Inventory;

public static class StockMovementEndpoints
{
    public static IEndpointRouteBuilder MapStockMovementEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var group = endpoints.MapGroup("/api/inventory/stock").WithTags("Inventory");

        group.MapGet("/movements", ListMovementsAsync)
            .RequireAuthorization(Permissions.Inventory.Stock.Read)
            .WithName("ListStockMovements")
            .WithSummary("Lists immutable stock movements ordered by posting time.");

        group.MapGet("/on-hand", GetOnHandAsync)
            .RequireAuthorization(Permissions.Inventory.Stock.Read)
            .WithName("GetStockOnHand")
            .WithSummary("Returns stock on hand derived from posted movement rows.");

        group.MapGet("/value", GetValueAsync)
            .RequireAuthorization(Permissions.Inventory.Stock.Read)
            .WithName("GetStockValue")
            .WithSummary(
                "Returns on-hand value and moving average cost derived from posted cost entries.");

        return endpoints;
    }

    private static async Task<IResult> ListMovementsAsync(
        [AsParameters] StockMovementListQuery query,
        StockMovementService service,
        CancellationToken cancellationToken) =>
        Results.Ok(await service.SearchAsync(query, cancellationToken));

    private static async Task<IResult> GetOnHandAsync(
        [AsParameters] StockSummaryQuery query,
        StockMovementService service,
        CancellationToken cancellationToken) =>
        Results.Ok(await service.GetOnHandAsync(query, cancellationToken));

    private static async Task<IResult> GetValueAsync(
        [AsParameters] StockValueQuery query,
        StockMovementService service,
        CancellationToken cancellationToken) =>
        Results.Ok(await service.GetValueAsync(query, cancellationToken));
}
