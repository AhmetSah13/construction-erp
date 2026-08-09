using ConstructionERP.Api.Validation;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Application.Security;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Api.Inventory;

public static class StockDocumentEndpoints
{
    public static IEndpointRouteBuilder MapStockDocumentEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapStockDocumentGroup(
            "/api/inventory/opening-stock-documents",
            "Inventory",
            StockDocumentType.OpeningStock,
            "OpeningStock");
        endpoints.MapStockDocumentGroup(
            "/api/inventory/adjustments",
            "Inventory",
            StockDocumentType.Adjustment,
            "StockAdjustment");

        return endpoints;
    }

    private static void MapStockDocumentGroup(
        this IEndpointRouteBuilder endpoints,
        string route,
        string tag,
        StockDocumentType type,
        string namePrefix)
    {
        var group = endpoints.MapGroup(route).WithTags(tag);

        group.MapGet(string.Empty, (
                [AsParameters] StockDocumentListQuery query,
                StockDocumentService documents,
                CancellationToken cancellationToken) =>
                documents.SearchAsync(type, query, cancellationToken))
            .RequireAuthorization(Permissions.Inventory.Stock.Read)
            .WithName($"List{namePrefix}Documents");

        group.MapGet("/{id:guid}", async (
                Guid id,
                StockDocumentService documents,
                CancellationToken cancellationToken) =>
                (await documents.GetAsync(id, type, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.Stock.Read)
            .WithName($"Get{namePrefix}Document");

        group.MapPost(string.Empty, async (
                StockDocumentWriteRequest request,
                StockDocumentService documents,
                CancellationToken cancellationToken) =>
                (await documents.CreateAsync(type, request, cancellationToken))
                    .ToHttpResult(document => Results.Created($"{route}/{document.Id}", document)))
            .RequireAuthorization(Permissions.Inventory.Stock.Create)
            .WithValidation<StockDocumentWriteRequest>()
            .WithName($"Create{namePrefix}Document");

        group.MapPut("/{id:guid}", async (
                Guid id,
                StockDocumentWriteRequest request,
                StockDocumentService documents,
                CancellationToken cancellationToken) =>
                (await documents.UpdateAsync(id, type, request, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.Stock.Update)
            .WithValidation<StockDocumentWriteRequest>()
            .WithName($"Update{namePrefix}Document");

        group.MapPost("/{id:guid}/post", async (
                Guid id,
                StockDocumentService documents,
                CancellationToken cancellationToken) =>
                (await documents.PostAsync(id, type, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.Stock.Post)
            .WithName($"Post{namePrefix}Document");

        group.MapPost("/{id:guid}/reverse", async (
                Guid id,
                StockDocumentService documents,
                CancellationToken cancellationToken) =>
                (await documents.ReverseAsync(id, type, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.Stock.Reverse)
            .WithName($"Reverse{namePrefix}Document");
    }
}
