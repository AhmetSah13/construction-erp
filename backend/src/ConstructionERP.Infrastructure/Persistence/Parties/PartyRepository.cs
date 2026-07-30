using System.Linq.Expressions;
using ConstructionERP.Application.Common;
using ConstructionERP.Application.Parties;
using ConstructionERP.Domain.Parties;
using Microsoft.EntityFrameworkCore;

namespace ConstructionERP.Infrastructure.Persistence.Parties;

/// <summary>
/// The Entity Framework Core implementation of <see cref="IPartyRepository"/>.
/// </summary>
internal sealed class PartyRepository(ConstructionErpDbContext dbContext) : IPartyRepository
{
    /// <summary>
    /// Projected in the database, so a list page never materialises a <see cref="Party"/> and
    /// never issues a second query per row for its roles.
    /// </summary>
    private static readonly Expression<Func<Party, PartyResponse>> ToResponse =
        party => new PartyResponse(
            party.Id,
            party.DisplayName,
            party.Kind,
            party.RoleAssignments
                .Select(assignment => assignment.Role)
                .OrderBy(role => role)
                .ToList(),
            party.TaxNumber,
            party.TaxOffice,
            party.Email,
            party.Phone,
            party.Address,
            party.IsArchived,
            party.CreatedAtUtc,
            party.UpdatedAtUtc);

    public async Task<PagedResult<PartyResponse>> SearchAsync(
        PartySearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = dbContext.Parties.AsNoTracking();

        if (!criteria.IncludeArchived)
        {
            query = query.Where(party => !party.IsArchived);
        }

        if (criteria.Kind is { } kind)
        {
            query = query.Where(party => party.Kind == kind);
        }

        if (criteria.Role is { } role)
        {
            query = query.Where(party =>
                party.RoleAssignments.Any(assignment => assignment.Role == role));
        }

        if (!string.IsNullOrWhiteSpace(criteria.Search))
        {
            // ILIKE is PostgreSQL's case-insensitive LIKE. Escaping keeps a literal '%' or
            // '_' in the search term from turning into a wildcard.
            var pattern = $"%{Like.Escape(criteria.Search.Trim())}%";

            query = query.Where(party =>
                EF.Functions.ILike(party.DisplayName, pattern, Like.EscapeCharacter)
                || (party.TaxNumber != null
                    && EF.Functions.ILike(party.TaxNumber, pattern, Like.EscapeCharacter))
                || (party.Email != null
                    && EF.Functions.ILike(party.Email, pattern, Like.EscapeCharacter)));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(party => party.DisplayName)
            .ThenBy(party => party.Id)
            .Skip(criteria.Pagination.Skip)
            .Take(criteria.Pagination.PageSize)
            .Select(ToResponse)
            .ToListAsync(cancellationToken);

        return new PagedResult<PartyResponse>(
            items,
            criteria.Pagination.Page,
            criteria.Pagination.PageSize,
            totalCount);
    }

    public async Task<PartyResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        await dbContext.Parties
            .AsNoTracking()
            .Where(party => party.Id == id)
            .Select(ToResponse)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<Party?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        await dbContext.Parties
            .Include(party => party.RoleAssignments)
            .FirstOrDefaultAsync(party => party.Id == id, cancellationToken);

    public void Add(Party party) => dbContext.Parties.Add(party);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);
}
