using ConstructionERP.Api.Validation;
using ConstructionERP.Application.Finance;
using ConstructionERP.Application.Projects;
using ConstructionERP.Application.Security;

namespace ConstructionERP.Api.Projects;

/// <summary>
/// The Projects HTTP surface.
/// </summary>
/// <remarks>
/// There is deliberately no <c>DELETE</c>. Every cost, document and audit record will hang
/// off a project; it is archived, never removed (CLAUDE.md rule 16).
/// </remarks>
public static class ProjectEndpoints
{
    public static IEndpointRouteBuilder MapProjectEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var group = endpoints.MapGroup("/api/projects").WithTags("Projects");

        group.MapGet(string.Empty, ListAsync)
            .RequireAuthorization(Permissions.Projects.Read)
            .WithName("ListProjects")
            .WithSummary("Searches projects. Archived projects are excluded unless asked for.");

        group.MapGet("/{id:guid}", GetAsync)
            .RequireAuthorization(Permissions.Projects.Read)
            .WithName("GetProject")
            .WithSummary("Reads a single project.");

        group.MapPost(string.Empty, CreateAsync)
            .RequireAuthorization(Permissions.Projects.Create)
            .WithValidation<ProjectWriteRequest>()
            .WithName("CreateProject")
            .WithSummary("Creates a project. The code must be unique, ignoring case.");

        group.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(Permissions.Projects.Update)
            .WithValidation<ProjectWriteRequest>()
            .WithName("UpdateProject")
            .WithSummary("Replaces a project. Archived projects cannot be modified.");

        group.MapPost("/{id:guid}/archive", ArchiveAsync)
            .RequireAuthorization(Permissions.Projects.Archive)
            .WithName("ArchiveProject")
            .WithSummary("Archives a project without deleting it.");

        group.MapPost("/{id:guid}/restore", RestoreAsync)
            .RequireAuthorization(Permissions.Projects.Restore)
            .WithName("RestoreProject")
            .WithSummary("Restores an archived project. Active projects are refused.");

        group.MapGet("/{projectId:guid}/cost-summary", GetCostSummaryAsync)
            .RequireAuthorization(Permissions.Projects.Read)
            .WithName("GetProjectCostSummary")
            .WithSummary(
                "Project cost from posted expense liability movements. Payments do not reduce cost.");

        return endpoints;
    }

    private static async Task<IResult> ListAsync(
        [AsParameters] ProjectListQuery query,
        ProjectService projects,
        CancellationToken cancellationToken) =>
        Results.Ok(await projects.SearchAsync(query, cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid id,
        ProjectService projects,
        CancellationToken cancellationToken) =>
        (await projects.GetAsync(id, cancellationToken)).ToOkResult();

    private static async Task<IResult> GetCostSummaryAsync(
        Guid projectId,
        [AsParameters] ProjectCostSummaryQuery query,
        FinanceSummaryService summaries,
        CancellationToken cancellationToken) =>
        (await summaries.GetProjectCostSummaryAsync(projectId, query, cancellationToken)).ToOkResult();

    private static async Task<IResult> CreateAsync(
        ProjectWriteRequest request,
        ProjectService projects,
        CancellationToken cancellationToken) =>
        (await projects.CreateAsync(request, cancellationToken))
            .ToHttpResult(project => Results.Created($"/api/projects/{project.Id}", project));

    private static async Task<IResult> UpdateAsync(
        Guid id,
        ProjectWriteRequest request,
        ProjectService projects,
        CancellationToken cancellationToken) =>
        (await projects.UpdateAsync(id, request, cancellationToken)).ToOkResult();

    private static async Task<IResult> ArchiveAsync(
        Guid id,
        ProjectService projects,
        CancellationToken cancellationToken) =>
        (await projects.ArchiveAsync(id, cancellationToken)).ToOkResult();

    private static async Task<IResult> RestoreAsync(
        Guid id,
        ProjectService projects,
        CancellationToken cancellationToken) =>
        (await projects.RestoreAsync(id, cancellationToken)).ToOkResult();
}
