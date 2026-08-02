using ConstructionERP.Api.Validation;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Application.Security;

namespace ConstructionERP.Api.Inventory;

/// <summary>
/// The Warehouses HTTP surface.
/// </summary>
/// <remarks>
/// There is deliberately no <c>DELETE</c>. Stock movements will hang off a warehouse; it is
/// archived, never removed (CLAUDE.md rule 16). The default "Ana Depo" warehouse (ADR-011) is
/// created by the initial migration, not by an endpoint.
/// </remarks>
public static class WarehouseEndpoints
{
    public static IEndpointRouteBuilder MapWarehouseEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var group = endpoints.MapGroup("/api/inventory/warehouses").WithTags("Inventory");

        group.MapGet(string.Empty, ListAsync)
            .RequireAuthorization(Permissions.Inventory.Warehouses.Read)
            .WithName("ListWarehouses")
            .WithSummary("Searches warehouses. Archived warehouses are excluded unless asked for.");

        group.MapGet("/{id:guid}", GetAsync)
            .RequireAuthorization(Permissions.Inventory.Warehouses.Read)
            .WithName("GetWarehouse")
            .WithSummary("Reads a single warehouse.");

        group.MapPost(string.Empty, CreateAsync)
            .RequireAuthorization(Permissions.Inventory.Warehouses.Create)
            .WithValidation<WarehouseWriteRequest>()
            .WithName("CreateWarehouse")
            .WithSummary("Creates a warehouse. The code must be unique, ignoring case.");

        group.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(Permissions.Inventory.Warehouses.Update)
            .WithValidation<WarehouseWriteRequest>()
            .WithName("UpdateWarehouse")
            .WithSummary("Replaces a warehouse. Archived warehouses cannot be modified.");

        group.MapPost("/{id:guid}/archive", ArchiveAsync)
            .RequireAuthorization(Permissions.Inventory.Warehouses.Archive)
            .WithName("ArchiveWarehouse")
            .WithSummary("Archives a warehouse without deleting it.");

        group.MapPost("/{id:guid}/restore", RestoreAsync)
            .RequireAuthorization(Permissions.Inventory.Warehouses.Restore)
            .WithName("RestoreWarehouse")
            .WithSummary("Restores an archived warehouse. Active warehouses are refused.");

        return endpoints;
    }

    private static async Task<IResult> ListAsync(
        [AsParameters] WarehouseListQuery query,
        WarehouseService warehouses,
        CancellationToken cancellationToken) =>
        Results.Ok(await warehouses.SearchAsync(query, cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid id,
        WarehouseService warehouses,
        CancellationToken cancellationToken) =>
        (await warehouses.GetAsync(id, cancellationToken)).ToOkResult();

    private static async Task<IResult> CreateAsync(
        WarehouseWriteRequest request,
        WarehouseService warehouses,
        CancellationToken cancellationToken) =>
        (await warehouses.CreateAsync(request, cancellationToken))
            .ToHttpResult(warehouse => Results.Created($"/api/inventory/warehouses/{warehouse.Id}", warehouse));

    private static async Task<IResult> UpdateAsync(
        Guid id,
        WarehouseWriteRequest request,
        WarehouseService warehouses,
        CancellationToken cancellationToken) =>
        (await warehouses.UpdateAsync(id, request, cancellationToken)).ToOkResult();

    private static async Task<IResult> ArchiveAsync(
        Guid id,
        WarehouseService warehouses,
        CancellationToken cancellationToken) =>
        (await warehouses.ArchiveAsync(id, cancellationToken)).ToOkResult();

    private static async Task<IResult> RestoreAsync(
        Guid id,
        WarehouseService warehouses,
        CancellationToken cancellationToken) =>
        (await warehouses.RestoreAsync(id, cancellationToken)).ToOkResult();
}
