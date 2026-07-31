using ConstructionERP.Api.Validation;
using ConstructionERP.Application.Finance;
using ConstructionERP.Application.Security;

namespace ConstructionERP.Api.Finance;

public static class CustomerReceivableEndpoints
{
    public static IEndpointRouteBuilder MapCustomerReceivableEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var g = endpoints.MapGroup("/api/customer-receivables").WithTags("CustomerReceivables");
        g.MapGet(string.Empty, async ([AsParameters] CustomerReceivableListQuery q, CustomerReceivableService s, CancellationToken ct) => Results.Ok(await s.SearchAsync(q, ct))).RequireAuthorization(Permissions.Finance.Receivables.Read);
        g.MapGet("/{id:guid}", async (Guid id, CustomerReceivableService s, CancellationToken ct) => (await s.GetAsync(id, ct)).ToOkResult()).RequireAuthorization(Permissions.Finance.Receivables.Read);
        g.MapPost(string.Empty, async (CustomerReceivableWriteRequest r, CustomerReceivableService s, CancellationToken ct) => (await s.CreateAsync(r, ct)).ToHttpResult(x => Results.Created($"/api/customer-receivables/{x.Id}", x))).RequireAuthorization(Permissions.Finance.Receivables.Create).WithValidation<CustomerReceivableWriteRequest>();
        g.MapPut("/{id:guid}", async (Guid id, CustomerReceivableWriteRequest r, CustomerReceivableService s, CancellationToken ct) => (await s.UpdateAsync(id, r, ct)).ToOkResult()).RequireAuthorization(Permissions.Finance.Receivables.Update).WithValidation<CustomerReceivableWriteRequest>();
        g.MapPost("/{id:guid}/post", async (Guid id, CustomerReceivableService s, CancellationToken ct) => (await s.PostAsync(id, ct)).ToOkResult()).RequireAuthorization(Permissions.Finance.Receivables.Post);
        g.MapPost("/{id:guid}/reverse", async (Guid id, CustomerReceivableService s, CancellationToken ct) => (await s.ReverseAsync(id, ct)).ToOkResult()).RequireAuthorization(Permissions.Finance.Receivables.Reverse);
        g.MapGet("/{id:guid}/settlement-summary", async (Guid id, CustomerCollectionService s, CancellationToken ct) => (await s.GetSettlementAsync(id, ct)).ToOkResult()).RequireAuthorization(Permissions.Finance.Receivables.Read);
        return endpoints;
    }
}
