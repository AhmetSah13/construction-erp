using ConstructionERP.Application.Common;
using ConstructionERP.Application.Projects;
using Microsoft.EntityFrameworkCore;
using ProjectEntity = ConstructionERP.Domain.Projects.Project;

namespace ConstructionERP.Infrastructure.Persistence.Projects;

/// <summary>
/// The Entity Framework Core implementation of <see cref="IProjectRepository"/>.
/// </summary>
internal sealed class ProjectRepository(ConstructionErpDbContext dbContext) : IProjectRepository
{
    public async Task<PagedResult<ProjectResponse>> SearchAsync(
        ProjectSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = dbContext.Projects.AsNoTracking();

        if (!criteria.IncludeArchived)
        {
            query = query.Where(project => !project.IsArchived);
        }

        if (criteria.Status is { } status)
        {
            query = query.Where(project => project.Status == status);
        }

        if (criteria.CustomerPartyId is { } customerPartyId)
        {
            query = query.Where(project => project.CustomerPartyId == customerPartyId);
        }

        if (!string.IsNullOrWhiteSpace(criteria.Search))
        {
            // ILIKE is PostgreSQL's case-insensitive LIKE. Escaping keeps a literal '%' or
            // '_' in the search term from turning into a wildcard.
            var pattern = $"%{Like.Escape(criteria.Search.Trim())}%";

            query = query.Where(project =>
                EF.Functions.ILike(project.Code, pattern, Like.EscapeCharacter)
                || EF.Functions.ILike(project.Name, pattern, Like.EscapeCharacter)
                || (project.Location != null
                    && EF.Functions.ILike(project.Location, pattern, Like.EscapeCharacter)));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await ToResponses(query.OrderBy(project => project.NormalizedCode))
            .Skip(criteria.Pagination.Skip)
            .Take(criteria.Pagination.PageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<ProjectResponse>(
            items,
            criteria.Pagination.Page,
            criteria.Pagination.PageSize,
            totalCount);
    }

    public async Task<ProjectResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        await ToResponses(dbContext.Projects.AsNoTracking().Where(project => project.Id == id))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<ProjectEntity?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        await dbContext.Projects.FirstOrDefaultAsync(project => project.Id == id, cancellationToken);

    public async Task<bool> CodeExistsAsync(
        string code,
        Guid? excludedProjectId = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedCode = ProjectEntity.NormalizeCode(code);

        // Matches the unique index on NormalizedCode, so the check is an index seek and asks
        // exactly the question the database will answer again when the row is written.
        return await dbContext.Projects.AnyAsync(
            project => project.NormalizedCode == normalizedCode
                       && (excludedProjectId == null || project.Id != excludedProjectId),
            cancellationToken);
    }

    public void Add(ProjectEntity project) => dbContext.Projects.Add(project);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);

    /// <summary>
    /// Projects to the response shape and resolves the customer's display name with a
    /// correlated subquery, so a page of projects is still a single round trip.
    /// </summary>
    private IQueryable<ProjectResponse> ToResponses(IQueryable<ProjectEntity> query) =>
        query.Select(project => new ProjectResponse(
            project.Id,
            project.Code,
            project.Name,
            project.CustomerPartyId,
            dbContext.Parties
                .Where(party => party.Id == project.CustomerPartyId)
                .Select(party => party.DisplayName)
                .FirstOrDefault(),
            project.Location,
            project.StartDate,
            project.ExpectedEndDate,
            project.Status,
            project.IsArchived,
            project.CreatedAtUtc,
            project.UpdatedAtUtc));
}
