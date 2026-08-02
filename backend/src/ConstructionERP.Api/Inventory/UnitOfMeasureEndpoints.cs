using ConstructionERP.Api.Validation;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Application.Security;

namespace ConstructionERP.Api.Inventory;

/// <summary>
/// The UnitsOfMeasure HTTP surface.
/// </summary>
/// <remarks>
/// There is deliberately no <c>DELETE</c>. A product may reference a unit of measure; it is
/// archived, never removed (CLAUDE.md rule 16).
/// </remarks>
public static class UnitOfMeasureEndpoints
{
    public static IEndpointRouteBuilder MapUnitOfMeasureEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var group = endpoints.MapGroup("/api/inventory/units-of-measure").WithTags("Inventory");

        group.MapGet(string.Empty, ListAsync)
            .RequireAuthorization(Permissions.Inventory.UnitsOfMeasure.Read)
            .WithName("ListUnitsOfMeasure")
            .WithSummary("Searches units of measure. Archived units are excluded unless asked for.");

        group.MapGet("/{id:guid}", GetAsync)
            .RequireAuthorization(Permissions.Inventory.UnitsOfMeasure.Read)
            .WithName("GetUnitOfMeasure")
            .WithSummary("Reads a single unit of measure.");

        group.MapPost(string.Empty, CreateAsync)
            .RequireAuthorization(Permissions.Inventory.UnitsOfMeasure.Create)
            .WithValidation<UnitOfMeasureWriteRequest>()
            .WithName("CreateUnitOfMeasure")
            .WithSummary("Creates a unit of measure. The code must be unique, ignoring case.");

        group.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(Permissions.Inventory.UnitsOfMeasure.Update)
            .WithValidation<UnitOfMeasureWriteRequest>()
            .WithName("UpdateUnitOfMeasure")
            .WithSummary("Replaces a unit of measure. Archived units cannot be modified.");

        group.MapPost("/{id:guid}/archive", ArchiveAsync)
            .RequireAuthorization(Permissions.Inventory.UnitsOfMeasure.Archive)
            .WithName("ArchiveUnitOfMeasure")
            .WithSummary("Archives a unit of measure without deleting it.");

        group.MapPost("/{id:guid}/restore", RestoreAsync)
            .RequireAuthorization(Permissions.Inventory.UnitsOfMeasure.Restore)
            .WithName("RestoreUnitOfMeasure")
            .WithSummary("Restores an archived unit of measure. Active units are refused.");

        return endpoints;
    }

    private static async Task<IResult> ListAsync(
        [AsParameters] UnitOfMeasureListQuery query,
        UnitOfMeasureService unitsOfMeasure,
        CancellationToken cancellationToken) =>
        Results.Ok(await unitsOfMeasure.SearchAsync(query, cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid id,
        UnitOfMeasureService unitsOfMeasure,
        CancellationToken cancellationToken) =>
        (await unitsOfMeasure.GetAsync(id, cancellationToken)).ToOkResult();

    private static async Task<IResult> CreateAsync(
        UnitOfMeasureWriteRequest request,
        UnitOfMeasureService unitsOfMeasure,
        CancellationToken cancellationToken) =>
        (await unitsOfMeasure.CreateAsync(request, cancellationToken))
            .ToHttpResult(unitOfMeasure =>
                Results.Created($"/api/inventory/units-of-measure/{unitOfMeasure.Id}", unitOfMeasure));

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UnitOfMeasureWriteRequest request,
        UnitOfMeasureService unitsOfMeasure,
        CancellationToken cancellationToken) =>
        (await unitsOfMeasure.UpdateAsync(id, request, cancellationToken)).ToOkResult();

    private static async Task<IResult> ArchiveAsync(
        Guid id,
        UnitOfMeasureService unitsOfMeasure,
        CancellationToken cancellationToken) =>
        (await unitsOfMeasure.ArchiveAsync(id, cancellationToken)).ToOkResult();

    private static async Task<IResult> RestoreAsync(
        Guid id,
        UnitOfMeasureService unitsOfMeasure,
        CancellationToken cancellationToken) =>
        (await unitsOfMeasure.RestoreAsync(id, cancellationToken)).ToOkResult();
}
