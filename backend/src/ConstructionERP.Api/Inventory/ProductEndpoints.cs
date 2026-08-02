using ConstructionERP.Api.Validation;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Application.Security;

namespace ConstructionERP.Api.Inventory;

/// <summary>
/// The Products HTTP surface.
/// </summary>
/// <remarks>
/// There is deliberately no <c>DELETE</c>. Stock movements will hang off a product; it is
/// archived, never removed (CLAUDE.md rule 16).
/// </remarks>
public static class ProductEndpoints
{
    public static IEndpointRouteBuilder MapProductEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var group = endpoints.MapGroup("/api/inventory/products").WithTags("Inventory");

        group.MapGet(string.Empty, ListAsync)
            .RequireAuthorization(Permissions.Inventory.Products.Read)
            .WithName("ListProducts")
            .WithSummary("Searches products. Archived products are excluded unless asked for.");

        group.MapGet("/{id:guid}", GetAsync)
            .RequireAuthorization(Permissions.Inventory.Products.Read)
            .WithName("GetProduct")
            .WithSummary("Reads a single product.");

        group.MapPost(string.Empty, CreateAsync)
            .RequireAuthorization(Permissions.Inventory.Products.Create)
            .WithValidation<ProductWriteRequest>()
            .WithName("CreateProduct")
            .WithSummary("Creates a product. The code must be unique, ignoring case.");

        group.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(Permissions.Inventory.Products.Update)
            .WithValidation<ProductWriteRequest>()
            .WithName("UpdateProduct")
            .WithSummary("Replaces a product. Archived products cannot be modified.");

        group.MapPost("/{id:guid}/archive", ArchiveAsync)
            .RequireAuthorization(Permissions.Inventory.Products.Archive)
            .WithName("ArchiveProduct")
            .WithSummary("Archives a product without deleting it.");

        group.MapPost("/{id:guid}/restore", RestoreAsync)
            .RequireAuthorization(Permissions.Inventory.Products.Restore)
            .WithName("RestoreProduct")
            .WithSummary("Restores an archived product. Active products are refused.");

        return endpoints;
    }

    private static async Task<IResult> ListAsync(
        [AsParameters] ProductListQuery query,
        ProductService products,
        CancellationToken cancellationToken) =>
        Results.Ok(await products.SearchAsync(query, cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid id,
        ProductService products,
        CancellationToken cancellationToken) =>
        (await products.GetAsync(id, cancellationToken)).ToOkResult();

    private static async Task<IResult> CreateAsync(
        ProductWriteRequest request,
        ProductService products,
        CancellationToken cancellationToken) =>
        (await products.CreateAsync(request, cancellationToken))
            .ToHttpResult(product => Results.Created($"/api/inventory/products/{product.Id}", product));

    private static async Task<IResult> UpdateAsync(
        Guid id,
        ProductWriteRequest request,
        ProductService products,
        CancellationToken cancellationToken) =>
        (await products.UpdateAsync(id, request, cancellationToken)).ToOkResult();

    private static async Task<IResult> ArchiveAsync(
        Guid id,
        ProductService products,
        CancellationToken cancellationToken) =>
        (await products.ArchiveAsync(id, cancellationToken)).ToOkResult();

    private static async Task<IResult> RestoreAsync(
        Guid id,
        ProductService products,
        CancellationToken cancellationToken) =>
        (await products.RestoreAsync(id, cancellationToken)).ToOkResult();
}
