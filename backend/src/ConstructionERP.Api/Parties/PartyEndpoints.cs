using ConstructionERP.Api.Validation;
using ConstructionERP.Application.Finance;
using ConstructionERP.Application.Parties;
using ConstructionERP.Application.Security;

namespace ConstructionERP.Api.Parties;

/// <summary>
/// The Parties HTTP surface.
/// </summary>
/// <remarks>
/// There is deliberately no <c>DELETE</c>. A party takes part in current accounts and, later,
/// in posted financial records; it is archived, never removed (CLAUDE.md rule 16).
/// </remarks>
public static class PartyEndpoints
{
    public static IEndpointRouteBuilder MapPartyEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var group = endpoints.MapGroup("/api/parties").WithTags("Parties");

        group.MapGet(string.Empty, ListAsync)
            .RequireAuthorization(Permissions.Parties.Read)
            .WithName("ListParties")
            .WithSummary("Searches parties. Archived parties are excluded unless asked for.");

        group.MapGet("/{id:guid}", GetAsync)
            .RequireAuthorization(Permissions.Parties.Read)
            .WithName("GetParty")
            .WithSummary("Reads a single party.");

        group.MapPost(string.Empty, CreateAsync)
            .RequireAuthorization(Permissions.Parties.Create)
            .WithValidation<PartyWriteRequest>()
            .WithName("CreateParty")
            .WithSummary("Creates a party with one or more roles.");

        group.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(Permissions.Parties.Update)
            .WithValidation<PartyWriteRequest>()
            .WithName("UpdateParty")
            .WithSummary("Replaces a party. Archived parties cannot be modified.");

        group.MapPost("/{id:guid}/archive", ArchiveAsync)
            .RequireAuthorization(Permissions.Parties.Archive)
            .WithName("ArchiveParty")
            .WithSummary("Archives a party without deleting it.");

        group.MapPost("/{id:guid}/restore", RestoreAsync)
            .RequireAuthorization(Permissions.Parties.Restore)
            .WithName("RestoreParty")
            .WithSummary("Restores an archived party. Active parties are refused.");

        group.MapGet("/{partyId:guid}/statement", GetStatementAsync)
            .RequireAuthorization(Permissions.Parties.Read)
            .WithName("GetPartyStatement")
            .WithSummary(
                "Derived supplier statement from financial movements. Archived parties remain reportable.");

        return endpoints;
    }

    private static async Task<IResult> ListAsync(
        [AsParameters] PartyListQuery query,
        PartyService parties,
        CancellationToken cancellationToken) =>
        Results.Ok(await parties.SearchAsync(query, cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid id,
        PartyService parties,
        CancellationToken cancellationToken) =>
        (await parties.GetAsync(id, cancellationToken)).ToOkResult();

    private static async Task<IResult> GetStatementAsync(
        Guid partyId,
        [AsParameters] PartyStatementQuery query,
        FinanceSummaryService summaries,
        CancellationToken cancellationToken) =>
        (await summaries.GetPartyStatementAsync(partyId, query, cancellationToken)).ToOkResult();

    private static async Task<IResult> CreateAsync(
        PartyWriteRequest request,
        PartyService parties,
        CancellationToken cancellationToken) =>
        (await parties.CreateAsync(request, cancellationToken))
            .ToHttpResult(party => Results.Created($"/api/parties/{party.Id}", party));

    private static async Task<IResult> UpdateAsync(
        Guid id,
        PartyWriteRequest request,
        PartyService parties,
        CancellationToken cancellationToken) =>
        (await parties.UpdateAsync(id, request, cancellationToken)).ToOkResult();

    private static async Task<IResult> ArchiveAsync(
        Guid id,
        PartyService parties,
        CancellationToken cancellationToken) =>
        (await parties.ArchiveAsync(id, cancellationToken)).ToOkResult();

    private static async Task<IResult> RestoreAsync(
        Guid id,
        PartyService parties,
        CancellationToken cancellationToken) =>
        (await parties.RestoreAsync(id, cancellationToken)).ToOkResult();
}
