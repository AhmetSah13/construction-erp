using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Projects;

namespace ConstructionERP.Application.Projects;

/// <summary>
/// How the Projects use cases reach storage.
/// </summary>
/// <remarks>
/// Specific rather than generic (CLAUDE.md rule 7). Reads that only feed a response return
/// the response shape so the customer name can be resolved by the same SQL statement instead
/// of a second round trip per row.
/// </remarks>
public interface IProjectRepository
{
    Task<PagedResult<ProjectResponse>> SearchAsync(
        ProjectSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    /// <summary>Reads a project for display. Returns <c>null</c> when it does not exist.</summary>
    Task<ProjectResponse?> FindResponseAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Loads a project for modification. Returns <c>null</c> when it does not exist.</summary>
    Task<Project?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether another project already uses this code, compared case-insensitively.
    /// </summary>
    /// <param name="excludedProjectId">
    /// The project being updated, so that keeping its own code is not reported as a clash.
    /// </param>
    Task<bool> CodeExistsAsync(
        string code,
        Guid? excludedProjectId = null,
        CancellationToken cancellationToken = default);

    void Add(Project project);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>The filter behind <c>GET /api/projects</c>.</summary>
public sealed record ProjectSearchCriteria(
    string? Search,
    ProjectStatus? Status,
    Guid? CustomerPartyId,
    bool IncludeArchived,
    Pagination Pagination);
