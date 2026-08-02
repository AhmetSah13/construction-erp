using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

/// <summary>
/// The Products use cases: search, read, create, update, archive and restore.
/// </summary>
/// <remarks>
/// Two rules here need the database and therefore cannot live in the validator or the entity:
/// a product code is unique across all products, and a product's base unit of measure must be
/// an existing, non-archived unit of measure.
/// </remarks>
public sealed class ProductService(
    IProductRepository products,
    IUnitOfMeasureRepository unitsOfMeasure,
    TimeProvider timeProvider)
{
    public Task<PagedResult<ProductResponse>> SearchAsync(
        ProductListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return products.SearchAsync(
            new ProductSearchCriteria(
                query.Search,
                query.BaseUnitOfMeasureId,
                // Archived records are excluded unless the caller asks for them.
                query.IncludeArchived ?? false,
                Pagination.From(query.Page, query.PageSize)),
            cancellationToken);
    }

    public async Task<OperationResult<ProductResponse>> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var product = await products.FindResponseAsync(id, cancellationToken);

        return product is null
            ? OperationResult.Failure<ProductResponse>(NotFound(id))
            : OperationResult.Success(product);
    }

    public async Task<OperationResult<ProductResponse>> CreateAsync(
        ProductWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var baseUnitError = await ValidateBaseUnitAsync(request.BaseUnitOfMeasureId!.Value, cancellationToken);

        if (baseUnitError is not null)
        {
            return OperationResult.Failure<ProductResponse>(baseUnitError);
        }

        if (await products.CodeExistsAsync(request.Code!, null, cancellationToken))
        {
            return OperationResult.Failure<ProductResponse>(DuplicateCode(request.Code!));
        }

        var product = Product.Create(DetailsOf(request), timeProvider.GetUtcNow().UtcDateTime);

        products.Add(product);

        await products.SaveChangesAsync(cancellationToken);

        var response = await products.FindResponseAsync(product.Id, cancellationToken);

        return OperationResult.Success(response!);
    }

    public async Task<OperationResult<ProductResponse>> UpdateAsync(
        Guid id,
        ProductWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var product = await products.FindAsync(id, cancellationToken);

        if (product is null)
        {
            return OperationResult.Failure<ProductResponse>(NotFound(id));
        }

        if (product.IsArchived)
        {
            return OperationResult.Failure<ProductResponse>(OperationError.Conflict(
                "Product is archived.",
                "An archived product cannot be modified."));
        }

        var baseUnitError = await ValidateBaseUnitAsync(request.BaseUnitOfMeasureId!.Value, cancellationToken);

        if (baseUnitError is not null)
        {
            return OperationResult.Failure<ProductResponse>(baseUnitError);
        }

        if (await products.CodeExistsAsync(request.Code!, id, cancellationToken))
        {
            return OperationResult.Failure<ProductResponse>(DuplicateCode(request.Code!));
        }

        product.Update(DetailsOf(request), timeProvider.GetUtcNow().UtcDateTime);

        await products.SaveChangesAsync(cancellationToken);

        var response = await products.FindResponseAsync(id, cancellationToken);

        return OperationResult.Success(response!);
    }

    public async Task<OperationResult<ProductResponse>> ArchiveAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var product = await products.FindAsync(id, cancellationToken);

        if (product is null)
        {
            return OperationResult.Failure<ProductResponse>(NotFound(id));
        }

        if (product.IsArchived)
        {
            return OperationResult.Failure<ProductResponse>(OperationError.Conflict(
                "Already archived.",
                "This product is already archived."));
        }

        product.Archive(timeProvider.GetUtcNow().UtcDateTime);

        await products.SaveChangesAsync(cancellationToken);

        var response = await products.FindResponseAsync(id, cancellationToken);

        return OperationResult.Success(response!);
    }

    public async Task<OperationResult<ProductResponse>> RestoreAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var product = await products.FindAsync(id, cancellationToken);

        if (product is null)
        {
            return OperationResult.Failure<ProductResponse>(NotFound(id));
        }

        if (!product.IsArchived)
        {
            return OperationResult.Failure<ProductResponse>(OperationError.Conflict(
                "Not archived.",
                "This product is not archived."));
        }

        product.Restore(timeProvider.GetUtcNow().UtcDateTime);

        await products.SaveChangesAsync(cancellationToken);

        var response = await products.FindResponseAsync(id, cancellationToken);

        return OperationResult.Success(response!);
    }

    /// <summary>
    /// Checks that the referenced base unit of measure points at a unit that may be used.
    /// </summary>
    private async Task<OperationError?> ValidateBaseUnitAsync(
        Guid baseUnitOfMeasureId,
        CancellationToken cancellationToken)
    {
        var unitOfMeasure = await unitsOfMeasure.FindAsync(baseUnitOfMeasureId, cancellationToken);

        if (unitOfMeasure is null)
        {
            return OperationError.Invalid(
                "baseUnitOfMeasureId",
                "The selected base unit of measure does not exist.");
        }

        if (unitOfMeasure.IsArchived)
        {
            return OperationError.Invalid(
                "baseUnitOfMeasureId",
                "The selected base unit of measure is archived and cannot be assigned to a product.");
        }

        return null;
    }

    private static ProductDetails DetailsOf(ProductWriteRequest request) =>
        new(request.Code, request.Name, request.BaseUnitOfMeasureId!.Value, request.Barcode);

    private static OperationError NotFound(Guid id) =>
        OperationError.NotFound($"No product exists with identifier {id}.");

    private static OperationError DuplicateCode(string code) =>
        OperationError.Conflict(
            "Duplicate product code.",
            $"Another product already uses the code '{code.Trim()}'.");
}
