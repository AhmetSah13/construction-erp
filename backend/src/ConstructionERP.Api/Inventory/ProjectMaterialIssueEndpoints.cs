using ConstructionERP.Api.Validation;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Application.Security;

namespace ConstructionERP.Api.Inventory;

public static class ProjectMaterialIssueEndpoints
{
    public static IEndpointRouteBuilder MapProjectMaterialIssueEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/inventory/project-material-issues")
            .WithTags("Inventory");

        group.MapGet(string.Empty, ([AsParameters] ProjectMaterialIssueListQuery query,
                ProjectMaterialIssueService service, CancellationToken cancellationToken) =>
                service.SearchAsync(query, cancellationToken))
            .RequireAuthorization(Permissions.Inventory.ProjectMaterialIssues.Read)
            .WithName("ListProjectMaterialIssues");

        group.MapGet("/{id:guid}", async (Guid id, ProjectMaterialIssueService service,
                CancellationToken cancellationToken) =>
                (await service.GetAsync(id, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.ProjectMaterialIssues.Read)
            .WithName("GetProjectMaterialIssue");

        group.MapPost(string.Empty, async (ProjectMaterialIssueWriteRequest request,
                ProjectMaterialIssueService service, CancellationToken cancellationToken) =>
                (await service.CreateAsync(request, cancellationToken)).ToHttpResult(
                    issue => Results.Created(
                        $"/api/inventory/project-material-issues/{issue.Id}", issue)))
            .RequireAuthorization(Permissions.Inventory.ProjectMaterialIssues.Create)
            .WithValidation<ProjectMaterialIssueWriteRequest>()
            .WithName("CreateProjectMaterialIssue");

        group.MapPut("/{id:guid}", async (Guid id, ProjectMaterialIssueWriteRequest request,
                ProjectMaterialIssueService service, CancellationToken cancellationToken) =>
                (await service.UpdateAsync(id, request, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.ProjectMaterialIssues.Update)
            .WithValidation<ProjectMaterialIssueWriteRequest>()
            .WithName("UpdateProjectMaterialIssue");

        group.MapPost("/{id:guid}/post", async (Guid id, ProjectMaterialIssueService service,
                CancellationToken cancellationToken) =>
                (await service.PostAsync(id, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.ProjectMaterialIssues.Post)
            .WithName("PostProjectMaterialIssue");

        group.MapPost("/{id:guid}/reverse", async (Guid id, ProjectMaterialIssueService service,
                CancellationToken cancellationToken) =>
                (await service.ReverseAsync(id, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.ProjectMaterialIssues.Reverse)
            .WithName("ReverseProjectMaterialIssue");

        return endpoints;
    }
}
