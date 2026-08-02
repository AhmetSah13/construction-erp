using ConstructionERP.Api.Validation;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Application.Security;

namespace ConstructionERP.Api.Inventory;

public static class SupplierReturnEndpoints
{
    public static IEndpointRouteBuilder MapSupplierReturnEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/inventory/supplier-returns").WithTags("Inventory");

        group.MapGet(string.Empty, ([AsParameters] SupplierReturnListQuery query,
                SupplierReturnService service, CancellationToken cancellationToken) =>
                service.SearchAsync(query, cancellationToken))
            .RequireAuthorization(Permissions.Inventory.SupplierReturns.Read)
            .WithName("ListSupplierReturns");

        group.MapGet("/{id:guid}", async (Guid id, SupplierReturnService service,
                CancellationToken cancellationToken) =>
                (await service.GetAsync(id, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.SupplierReturns.Read)
            .WithName("GetSupplierReturn");

        group.MapPost(string.Empty, async (SupplierReturnWriteRequest request,
                SupplierReturnService service, CancellationToken cancellationToken) =>
                (await service.CreateAsync(request, cancellationToken)).ToHttpResult(
                    supplierReturn => Results.Created(
                        $"/api/inventory/supplier-returns/{supplierReturn.Id}", supplierReturn)))
            .RequireAuthorization(Permissions.Inventory.SupplierReturns.Create)
            .WithValidation<SupplierReturnWriteRequest>()
            .WithName("CreateSupplierReturn");

        group.MapPut("/{id:guid}", async (Guid id, SupplierReturnWriteRequest request,
                SupplierReturnService service, CancellationToken cancellationToken) =>
                (await service.UpdateAsync(id, request, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.SupplierReturns.Update)
            .WithValidation<SupplierReturnWriteRequest>()
            .WithName("UpdateSupplierReturn");

        group.MapPost("/{id:guid}/post", async (Guid id, SupplierReturnService service,
                CancellationToken cancellationToken) =>
                (await service.PostAsync(id, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.SupplierReturns.Post)
            .WithName("PostSupplierReturn");

        group.MapPost("/{id:guid}/reverse", async (Guid id, SupplierReturnService service,
                CancellationToken cancellationToken) =>
                (await service.ReverseAsync(id, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.SupplierReturns.Reverse)
            .WithName("ReverseSupplierReturn");

        return endpoints;
    }
}
