using ConstructionERP.Api.Validation;
using ConstructionERP.Application.Finance;
using ConstructionERP.Application.Security;

namespace ConstructionERP.Api.Finance;

public static class CustomerCollectionEndpoints
{
    public static IEndpointRouteBuilder MapCustomerCollectionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var g = endpoints.MapGroup("/api/customer-collections").WithTags("CustomerCollections");
        g.MapGet(string.Empty, async ([AsParameters] CustomerCollectionListQuery q, CustomerCollectionService s, CancellationToken ct) => Results.Ok(await s.SearchAsync(q, ct))).RequireAuthorization(Permissions.Finance.Collections.Read);
        g.MapGet("/{id:guid}", async (Guid id, CustomerCollectionService s, CancellationToken ct) => (await s.GetAsync(id, ct)).ToOkResult()).RequireAuthorization(Permissions.Finance.Collections.Read);
        g.MapPost(string.Empty, async (CustomerCollectionWriteRequest r, CustomerCollectionService s, CancellationToken ct) => (await s.CreateAsync(r, ct)).ToHttpResult(x => Results.Created($"/api/customer-collections/{x.Id}", x))).RequireAuthorization(Permissions.Finance.Collections.Create).WithValidation<CustomerCollectionWriteRequest>();
        g.MapPut("/{id:guid}", async (Guid id, CustomerCollectionWriteRequest r, CustomerCollectionService s, CancellationToken ct) => (await s.UpdateAsync(id, r, ct)).ToOkResult()).RequireAuthorization(Permissions.Finance.Collections.Update).WithValidation<CustomerCollectionWriteRequest>();
        g.MapPost("/{id:guid}/post", async (Guid id, CustomerCollectionService s, CancellationToken ct) => (await s.PostAsync(id, ct)).ToOkResult()).RequireAuthorization(Permissions.Finance.Collections.Post);
        g.MapPost("/{id:guid}/reverse", async (Guid id, CustomerCollectionService s, CancellationToken ct) => (await s.ReverseAsync(id, ct)).ToOkResult()).RequireAuthorization(Permissions.Finance.Collections.Reverse);
        return endpoints;
    }
}
