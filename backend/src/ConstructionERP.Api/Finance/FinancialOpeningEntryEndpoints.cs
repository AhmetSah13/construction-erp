using ConstructionERP.Api.Validation;
using ConstructionERP.Application.Finance;
using ConstructionERP.Application.Security;

namespace ConstructionERP.Api.Finance;

/// <summary>
/// Financial-onboarding HTTP surface. There is deliberately no DELETE: a posted opening entry
/// is corrected by an explicit reversal, never removed (CLAUDE.md rules 16 and 17).
/// </summary>
public static class FinancialOpeningEntryEndpoints
{
    public static IEndpointRouteBuilder MapFinancialOpeningEntryEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var group = endpoints
            .MapGroup("/api/financial-opening-entries")
            .WithTags("FinancialOpeningEntries");

        group.MapGet(string.Empty, ListAsync)
            .RequireAuthorization(Permissions.Finance.OpeningEntries.Read)
            .WithName("ListFinancialOpeningEntries")
            .WithSummary("Searches supplier, customer and account opening entries.");

        group.MapGet("/{id:guid}", GetAsync)
            .RequireAuthorization(Permissions.Finance.OpeningEntries.Read)
            .WithName("GetFinancialOpeningEntry")
            .WithSummary("Reads a single opening entry.");

        group.MapPost(string.Empty, CreateAsync)
            .RequireAuthorization(Permissions.Finance.OpeningEntries.Create)
            .WithValidation<FinancialOpeningEntryWriteRequest>()
            .WithName("CreateFinancialOpeningEntry")
            .WithSummary("Creates a draft opening entry. Drafts have no financial effect.");

        group.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(Permissions.Finance.OpeningEntries.Update)
            .WithValidation<FinancialOpeningEntryWriteRequest>()
            .WithName("UpdateFinancialOpeningEntry")
            .WithSummary("Replaces a draft opening entry. Posted entries are immutable.");

        group.MapPost("/{id:guid}/post", PostAsync)
            .RequireAuthorization(Permissions.Finance.OpeningEntries.Post)
            .WithName("PostFinancialOpeningEntry")
            .WithSummary("Posts a draft opening entry, appending exactly one movement.");

        group.MapPost("/{id:guid}/reverse", ReverseAsync)
            .RequireAuthorization(Permissions.Finance.OpeningEntries.Reverse)
            .WithName("ReverseFinancialOpeningEntry")
            .WithSummary(
                "Reverses a posted opening entry with a counter-record and one opposite movement. "
                + "Refused while active posted payments or collections settle it.");

        group.MapGet("/{id:guid}/settlement-summary", GetSettlementSummaryAsync)
            .RequireAuthorization(Permissions.Finance.OpeningEntries.Read)
            .WithName("GetFinancialOpeningEntrySettlementSummary")
            .WithSummary(
                "Derived settlement figures for a supplier or customer opening. Account balance "
                + "openings are not settlement targets and are refused.");

        return endpoints;
    }

    private static async Task<IResult> ListAsync(
        [AsParameters] FinancialOpeningEntryListQuery query,
        FinancialOpeningEntryService openingEntries,
        CancellationToken cancellationToken) =>
        Results.Ok(await openingEntries.SearchAsync(query, cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid id,
        FinancialOpeningEntryService openingEntries,
        CancellationToken cancellationToken) =>
        (await openingEntries.GetAsync(id, cancellationToken)).ToOkResult();

    private static async Task<IResult> CreateAsync(
        FinancialOpeningEntryWriteRequest request,
        FinancialOpeningEntryService openingEntries,
        CancellationToken cancellationToken) =>
        (await openingEntries.CreateAsync(request, cancellationToken)).ToHttpResult(entry =>
            Results.Created($"/api/financial-opening-entries/{entry.Id}", entry));

    private static async Task<IResult> UpdateAsync(
        Guid id,
        FinancialOpeningEntryWriteRequest request,
        FinancialOpeningEntryService openingEntries,
        CancellationToken cancellationToken) =>
        (await openingEntries.UpdateAsync(id, request, cancellationToken)).ToOkResult();

    private static async Task<IResult> PostAsync(
        Guid id,
        FinancialOpeningEntryService openingEntries,
        CancellationToken cancellationToken) =>
        (await openingEntries.PostAsync(id, cancellationToken)).ToOkResult();

    private static async Task<IResult> ReverseAsync(
        Guid id,
        FinancialOpeningEntryService openingEntries,
        CancellationToken cancellationToken) =>
        (await openingEntries.ReverseAsync(id, cancellationToken)).ToOkResult();

    private static async Task<IResult> GetSettlementSummaryAsync(
        Guid id,
        FinancialOpeningEntryService openingEntries,
        CancellationToken cancellationToken) =>
        (await openingEntries.GetSettlementSummaryAsync(id, cancellationToken)).ToOkResult();
}
