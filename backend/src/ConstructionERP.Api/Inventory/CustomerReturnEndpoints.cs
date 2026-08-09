using ConstructionERP.Api.Validation;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Application.Security;

namespace ConstructionERP.Api.Inventory;

public static class CustomerReturnEndpoints
{
    public static IEndpointRouteBuilder MapCustomerReturnEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/inventory/customer-returns")
            .WithTags("Inventory");

        group.MapGet(string.Empty, ([AsParameters] CustomerReturnListQuery query,
                CustomerReturnService service, CancellationToken cancellationToken) =>
                service.SearchAsync(query, cancellationToken))
            .RequireAuthorization(Permissions.Inventory.CustomerReturns.Read)
            .WithName("ListCustomerReturns");

        group.MapGet("/{id:guid}", async (Guid id, CustomerReturnService service,
                CancellationToken cancellationToken) =>
                (await service.GetAsync(id, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.CustomerReturns.Read)
            .WithName("GetCustomerReturn");

        group.MapPost(string.Empty, async (CustomerReturnWriteRequest request,
                CustomerReturnService service, CancellationToken cancellationToken) =>
                (await service.CreateAsync(request, cancellationToken)).ToHttpResult(
                    item => Results.Created($"/api/inventory/customer-returns/{item.Id}", item)))
            .RequireAuthorization(Permissions.Inventory.CustomerReturns.Create)
            .WithValidation<CustomerReturnWriteRequest>()
            .WithName("CreateCustomerReturn");

        group.MapPut("/{id:guid}", async (Guid id, CustomerReturnWriteRequest request,
                CustomerReturnService service, CancellationToken cancellationToken) =>
                (await service.UpdateAsync(id, request, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.CustomerReturns.Update)
            .WithValidation<CustomerReturnWriteRequest>()
            .WithName("UpdateCustomerReturn");

        group.MapPost("/{id:guid}/post", async (Guid id, CustomerReturnService service,
                CancellationToken cancellationToken) =>
                (await service.PostAsync(id, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.CustomerReturns.Post)
            .WithName("PostCustomerReturn");

        group.MapPost("/{id:guid}/reverse", async (Guid id, CustomerReturnService service,
                CancellationToken cancellationToken) =>
                (await service.ReverseAsync(id, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.CustomerReturns.Reverse)
            .WithName("ReverseCustomerReturn");

        return endpoints;
    }
}
