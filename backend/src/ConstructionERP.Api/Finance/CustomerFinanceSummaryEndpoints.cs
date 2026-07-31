using ConstructionERP.Api.Validation;
using ConstructionERP.Application.Finance;
using ConstructionERP.Application.Security;

namespace ConstructionERP.Api.Finance;

public static class CustomerFinanceSummaryEndpoints
{
    public static IEndpointRouteBuilder MapCustomerFinanceSummaryEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/parties/{partyId:guid}/receivable-statement",
            async (Guid partyId, [AsParameters] ReceivableStatementQuery q, FinanceSummaryService s, CancellationToken ct) =>
                (await s.GetReceivableStatementAsync(partyId, q, ct)).ToOkResult())
            .RequireAuthorization(Permissions.Finance.Receivables.Read);
        endpoints.MapGet("/api/projects/{projectId:guid}/revenue-summary",
            async (Guid projectId, FinanceSummaryService s, CancellationToken ct) =>
                (await s.GetProjectRevenueSummaryAsync(projectId, ct)).ToOkResult())
            .RequireAuthorization(Permissions.Finance.Receivables.Read);
        return endpoints;
    }
}
