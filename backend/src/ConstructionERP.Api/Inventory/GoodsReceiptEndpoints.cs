using ConstructionERP.Api.Validation;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Application.Security;

namespace ConstructionERP.Api.Inventory;

public static class GoodsReceiptEndpoints
{
    public static IEndpointRouteBuilder MapGoodsReceiptEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/inventory/goods-receipts").WithTags("Inventory");

        group.MapGet(string.Empty, ([AsParameters] GoodsReceiptListQuery query,
                GoodsReceiptService service, CancellationToken cancellationToken) =>
                service.SearchAsync(query, cancellationToken))
            .RequireAuthorization(Permissions.Inventory.Purchasing.Read)
            .WithName("ListGoodsReceipts");

        group.MapGet("/{id:guid}", async (Guid id, GoodsReceiptService service,
                CancellationToken cancellationToken) =>
                (await service.GetAsync(id, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.Purchasing.Read)
            .WithName("GetGoodsReceipt");

        group.MapPost(string.Empty, async (GoodsReceiptWriteRequest request,
                GoodsReceiptService service, CancellationToken cancellationToken) =>
                (await service.CreateAsync(request, cancellationToken)).ToHttpResult(
                    receipt => Results.Created($"/api/inventory/goods-receipts/{receipt.Id}", receipt)))
            .RequireAuthorization(Permissions.Inventory.Purchasing.Create)
            .WithValidation<GoodsReceiptWriteRequest>()
            .WithName("CreateGoodsReceipt");

        group.MapPut("/{id:guid}", async (Guid id, GoodsReceiptWriteRequest request,
                GoodsReceiptService service, CancellationToken cancellationToken) =>
                (await service.UpdateAsync(id, request, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.Purchasing.Update)
            .WithValidation<GoodsReceiptWriteRequest>()
            .WithName("UpdateGoodsReceipt");

        group.MapPost("/{id:guid}/post", async (Guid id, GoodsReceiptService service,
                CancellationToken cancellationToken) =>
                (await service.PostAsync(id, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.Purchasing.Post)
            .WithName("PostGoodsReceipt");

        group.MapPost("/{id:guid}/reverse", async (Guid id, GoodsReceiptService service,
                CancellationToken cancellationToken) =>
                (await service.ReverseAsync(id, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.Purchasing.Reverse)
            .WithName("ReverseGoodsReceipt");

        return endpoints;
    }
}
