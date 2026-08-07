using ConstructionERP.Api.Validation;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Application.Security;

namespace ConstructionERP.Api.Inventory;

public static class MaterialSaleEndpoints
{
    public static IEndpointRouteBuilder MapMaterialSaleEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/inventory/material-sales")
            .WithTags("Inventory");

        group.MapGet(string.Empty, ([AsParameters] MaterialSaleListQuery query,
                MaterialSaleService service, CancellationToken cancellationToken) =>
                service.SearchAsync(query, cancellationToken))
            .RequireAuthorization(Permissions.Inventory.MaterialSales.Read)
            .WithName("ListMaterialSales");

        group.MapGet("/{id:guid}", async (Guid id, MaterialSaleService service,
                CancellationToken cancellationToken) =>
                (await service.GetAsync(id, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.MaterialSales.Read)
            .WithName("GetMaterialSale");

        group.MapPost(string.Empty, async (MaterialSaleWriteRequest request,
                MaterialSaleService service, CancellationToken cancellationToken) =>
                (await service.CreateAsync(request, cancellationToken)).ToHttpResult(
                    sale => Results.Created($"/api/inventory/material-sales/{sale.Id}", sale)))
            .RequireAuthorization(Permissions.Inventory.MaterialSales.Create)
            .WithValidation<MaterialSaleWriteRequest>()
            .WithName("CreateMaterialSale");

        group.MapPut("/{id:guid}", async (Guid id, MaterialSaleWriteRequest request,
                MaterialSaleService service, CancellationToken cancellationToken) =>
                (await service.UpdateAsync(id, request, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.MaterialSales.Update)
            .WithValidation<MaterialSaleWriteRequest>()
            .WithName("UpdateMaterialSale");

        group.MapPost("/{id:guid}/post", async (Guid id, MaterialSaleService service,
                CancellationToken cancellationToken) =>
                (await service.PostAsync(id, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.MaterialSales.Post)
            .WithName("PostMaterialSale");

        group.MapPost("/{id:guid}/reverse", async (Guid id, MaterialSaleService service,
                CancellationToken cancellationToken) =>
                (await service.ReverseAsync(id, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.MaterialSales.Reverse)
            .WithName("ReverseMaterialSale");

        return endpoints;
    }
}
