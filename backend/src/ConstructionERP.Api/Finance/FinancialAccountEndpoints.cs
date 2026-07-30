using ConstructionERP.Api.Validation;
using ConstructionERP.Application.Finance;
using ConstructionERP.Application.Security;

namespace ConstructionERP.Api.Finance;

/// <summary>Cash and bank account HTTP surface. No DELETE — accounts are archived.</summary>
public static class FinancialAccountEndpoints
{
    public static IEndpointRouteBuilder MapFinancialAccountEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var group = endpoints.MapGroup("/api/financial-accounts").WithTags("FinancialAccounts");

        group.MapGet(string.Empty, ListAsync)
            .RequireAuthorization(Permissions.Finance.Accounts.Read)
            .WithName("ListFinancialAccounts")
            .WithSummary("Searches cash and bank accounts.");

        group.MapGet("/{id:guid}", GetAsync)
            .RequireAuthorization(Permissions.Finance.Accounts.Read)
            .WithName("GetFinancialAccount")
            .WithSummary("Reads a single financial account.");

        group.MapPost(string.Empty, CreateAsync)
            .RequireAuthorization(Permissions.Finance.Accounts.Create)
            .WithValidation<FinancialAccountWriteRequest>()
            .WithName("CreateFinancialAccount")
            .WithSummary("Creates a cash or bank account.");

        group.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(Permissions.Finance.Accounts.Update)
            .WithValidation<FinancialAccountWriteRequest>()
            .WithName("UpdateFinancialAccount")
            .WithSummary("Replaces a financial account. Archived accounts are refused.");

        group.MapPost("/{id:guid}/archive", ArchiveAsync)
            .RequireAuthorization(Permissions.Finance.Accounts.Archive)
            .WithName("ArchiveFinancialAccount")
            .WithSummary("Archives a financial account without deleting it.");

        group.MapGet("/{accountId:guid}/summary", GetSummaryAsync)
            .RequireAuthorization(Permissions.Finance.Accounts.Read)
            .WithName("GetFinancialAccountSummary")
            .WithSummary(
                "Derived outflow totals for a cash or bank account. Not a real-world bank balance.");

        group.MapGet("/{accountId:guid}/movements", ListMovementsAsync)
            .RequireAuthorization(Permissions.Finance.Accounts.Read)
            .WithName("ListFinancialAccountMovements")
            .WithSummary("Paginated payment movements for a financial account.");

        return endpoints;
    }

    private static async Task<IResult> ListAsync(
        [AsParameters] FinancialAccountListQuery query,
        FinancialAccountService accounts,
        CancellationToken cancellationToken) =>
        Results.Ok(await accounts.SearchAsync(query, cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid id,
        FinancialAccountService accounts,
        CancellationToken cancellationToken) =>
        (await accounts.GetAsync(id, cancellationToken)).ToOkResult();

    private static async Task<IResult> GetSummaryAsync(
        Guid accountId,
        FinanceSummaryService summaries,
        CancellationToken cancellationToken) =>
        (await summaries.GetFinancialAccountSummaryAsync(accountId, cancellationToken)).ToOkResult();

    private static async Task<IResult> ListMovementsAsync(
        Guid accountId,
        [AsParameters] FinancialAccountMovementListQuery query,
        FinanceSummaryService summaries,
        CancellationToken cancellationToken) =>
        (await summaries.GetFinancialAccountMovementsAsync(accountId, query, cancellationToken))
            .ToOkResult();

    private static async Task<IResult> CreateAsync(
        FinancialAccountWriteRequest request,
        FinancialAccountService accounts,
        CancellationToken cancellationToken) =>
        (await accounts.CreateAsync(request, cancellationToken))
            .ToHttpResult(account => Results.Created($"/api/financial-accounts/{account.Id}", account));

    private static async Task<IResult> UpdateAsync(
        Guid id,
        FinancialAccountWriteRequest request,
        FinancialAccountService accounts,
        CancellationToken cancellationToken) =>
        (await accounts.UpdateAsync(id, request, cancellationToken)).ToOkResult();

    private static async Task<IResult> ArchiveAsync(
        Guid id,
        FinancialAccountService accounts,
        CancellationToken cancellationToken) =>
        (await accounts.ArchiveAsync(id, cancellationToken)).ToOkResult();
}
