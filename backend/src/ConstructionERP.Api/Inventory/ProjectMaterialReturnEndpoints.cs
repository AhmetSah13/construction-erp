using ConstructionERP.Api.Validation;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Application.Security;

namespace ConstructionERP.Api.Inventory;

public static class ProjectMaterialReturnEndpoints
{
    public static IEndpointRouteBuilder MapProjectMaterialReturnEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/inventory/project-material-returns")
            .WithTags("Inventory");

        group.MapGet(string.Empty, ([AsParameters] ProjectMaterialReturnListQuery query,
                ProjectMaterialReturnService service, CancellationToken cancellationToken) =>
                service.SearchAsync(query, cancellationToken))
            .RequireAuthorization(Permissions.Inventory.ProjectMaterialReturns.Read)
            .WithName("ListProjectMaterialReturns");

        group.MapGet("/{id:guid}", async (Guid id, ProjectMaterialReturnService service,
                CancellationToken cancellationToken) =>
                (await service.GetAsync(id, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.ProjectMaterialReturns.Read)
            .WithName("GetProjectMaterialReturn");

        group.MapPost(string.Empty, async (ProjectMaterialReturnWriteRequest request,
                ProjectMaterialReturnService service, CancellationToken cancellationToken) =>
                (await service.CreateAsync(request, cancellationToken)).ToHttpResult(
                    projectReturn => Results.Created(
                        $"/api/inventory/project-material-returns/{projectReturn.Id}", projectReturn)))
            .RequireAuthorization(Permissions.Inventory.ProjectMaterialReturns.Create)
            .WithValidation<ProjectMaterialReturnWriteRequest>()
            .WithName("CreateProjectMaterialReturn");

        group.MapPut("/{id:guid}", async (Guid id, ProjectMaterialReturnWriteRequest request,
                ProjectMaterialReturnService service, CancellationToken cancellationToken) =>
                (await service.UpdateAsync(id, request, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.ProjectMaterialReturns.Update)
            .WithValidation<ProjectMaterialReturnWriteRequest>()
            .WithName("UpdateProjectMaterialReturn");

        group.MapPost("/{id:guid}/post", async (Guid id, ProjectMaterialReturnService service,
                CancellationToken cancellationToken) =>
                (await service.PostAsync(id, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.ProjectMaterialReturns.Post)
            .WithName("PostProjectMaterialReturn");

        group.MapPost("/{id:guid}/reverse", async (Guid id, ProjectMaterialReturnService service,
                CancellationToken cancellationToken) =>
                (await service.ReverseAsync(id, cancellationToken)).ToOkResult())
            .RequireAuthorization(Permissions.Inventory.ProjectMaterialReturns.Reverse)
            .WithName("ReverseProjectMaterialReturn");

        return endpoints;
    }
}
