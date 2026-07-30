using ConstructionERP.Domain.Projects;

namespace ConstructionERP.Application.Projects;

/// <summary>A project as returned by every project endpoint, in lists and singly.</summary>
/// <param name="CustomerDisplayName">
/// Denormalised for display only, resolved by the query. It is never stored on the project.
/// </param>
public sealed record ProjectResponse(
    Guid Id,
    string Code,
    string Name,
    Guid? CustomerPartyId,
    string? CustomerDisplayName,
    string? Location,
    DateOnly? StartDate,
    DateOnly? ExpectedEndDate,
    ProjectStatus Status,
    bool IsArchived,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

/// <summary>
/// The body of <c>POST /api/projects</c> and <c>PUT /api/projects/{id}</c>.
/// </summary>
/// <remarks>
/// One type for both, because <c>PUT</c> replaces the record in full and the two bodies must
/// satisfy the same rules.
/// </remarks>
public sealed record ProjectWriteRequest(
    string? Code,
    string? Name,
    ProjectStatus? Status = null,
    Guid? CustomerPartyId = null,
    string? Location = null,
    DateOnly? StartDate = null,
    DateOnly? ExpectedEndDate = null);

/// <summary>The query string of <c>GET /api/projects</c>.</summary>
public sealed record ProjectListQuery(
    string? Search = null,
    ProjectStatus? Status = null,
    Guid? CustomerPartyId = null,
    bool? IncludeArchived = null,
    int? Page = null,
    int? PageSize = null);
