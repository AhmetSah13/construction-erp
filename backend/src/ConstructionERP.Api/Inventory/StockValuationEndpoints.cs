using ConstructionERP.Api.Validation;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Application.Security;

namespace ConstructionERP.Api.Inventory;

public static class StockValuationEndpoints
{
    private const string Route = "/api/inventory/stock-valuation-openings";

    public static IEndpointRouteBuilder MapStockValuationEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var group = endpoints.MapGroup(Route).WithTags("Inventory");

        group.MapGet("/status", (
                StockValuationOpeningService valuation,
                CancellationToken cancellationToken) =>
                valuation.GetStatusAsync(cancellationToken))
            .RequireAuthorization(Permissions.Inventory.Valuation.Read)
            .WithName("GetStockValuationStatus")
            .WithSummary("Reports whether stock valuation is active and from which instant.");

        group.MapGet("/coverage", (
                StockValuationOpeningService valuation,
                CancellationToken cancellationToken) =>
                valuation.GetCoverageAsync(cancellationToken))
            .RequireAuthorization(Permissions.Inventory.Valuation.Read)
            .WithName("GetStockValuationCoverage")
            .WithSummary("Lists the product and warehouse pairs an opening valuation must cover.");

        group.MapGet(string.Empty, (
                [AsParameters] StockValuationOpeningListQuery query,
                StockValuationOpeningService valuation,
                CancellationToken cancellationToken) =>
                valuation.SearchAsync(query, cancellationToken))
            .RequireAuthorization(Permissions.Inventory.Valuation.Read)
            .WithName("ListStockValuationOpenings");

        group.MapGet("/{id:guid}", async (
                Guid id,
                StockValuationOpeningService valuation,
                CancellationToken cancellationToken) =>
                (await valuation.GetAsync(id, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.Valuation.Read)
            .WithName("GetStockValuationOpening");

        group.MapPost(string.Empty, async (
                StockValuationOpeningWriteRequest request,
                StockValuationOpeningService valuation,
                CancellationToken cancellationToken) =>
                (await valuation.CreateAsync(request, cancellationToken))
                    .ToHttpResult(opening => Results.Created($"{Route}/{opening.Id}", opening)))
            .RequireAuthorization(Permissions.Inventory.Valuation.Create)
            .WithValidation<StockValuationOpeningWriteRequest>()
            .WithName("CreateStockValuationOpening");

        group.MapPut("/{id:guid}", async (
                Guid id,
                StockValuationOpeningWriteRequest request,
                StockValuationOpeningService valuation,
                CancellationToken cancellationToken) =>
                (await valuation.UpdateAsync(id, request, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.Valuation.Update)
            .WithValidation<StockValuationOpeningWriteRequest>()
            .WithName("UpdateStockValuationOpening");

        group.MapPost("/{id:guid}/post", async (
                Guid id,
                StockValuationOpeningService valuation,
                CancellationToken cancellationToken) =>
                (await valuation.PostAsync(id, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.Valuation.Post)
            .WithName("PostStockValuationOpening")
            .WithSummary("Activates stock valuation from this instant.");

        group.MapPost("/{id:guid}/reverse", async (
                Guid id,
                StockValuationOpeningService valuation,
                CancellationToken cancellationToken) =>
                (await valuation.ReverseAsync(id, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.Valuation.Reverse)
            .WithName("ReverseStockValuationOpening")
            .WithSummary("Withdraws an opening valuation that no stock movement depends on yet.");

        return endpoints;
    }
}
