using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Parties;

namespace ConstructionERP.Application.Parties;

/// <summary>
/// How the Parties use cases reach storage.
/// </summary>
/// <remarks>
/// Deliberately specific rather than generic (CLAUDE.md rule 7): every method exists because
/// a use case in <see cref="PartyService"/> needs exactly it. Reads that only feed a response
/// return the response shape so that the query can project in the database instead of
/// materialising entities the caller immediately discards.
/// </remarks>
public interface IPartyRepository
{
    Task<PagedResult<PartyResponse>> SearchAsync(
        PartySearchCriteria criteria,
        CancellationToken cancellationToken = default);

    /// <summary>Reads a party for display. Returns <c>null</c> when it does not exist.</summary>
    Task<PartyResponse?> FindResponseAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads a party, with its role assignments, for modification. Returns <c>null</c> when it
    /// does not exist.
    /// </summary>
    Task<Party?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    void Add(Party party);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>The filter behind <c>GET /api/parties</c>.</summary>
public sealed record PartySearchCriteria(
    string? Search,
    PartyRole? Role,
    PartyKind? Kind,
    bool IncludeArchived,
    Pagination Pagination);
