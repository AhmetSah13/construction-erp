using ConstructionERP.Application.Common;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using ProductEntity = ConstructionERP.Domain.Inventory.Product;

namespace ConstructionERP.Infrastructure.Persistence.Inventory;

/// <summary>
/// The Entity Framework Core implementation of <see cref="IProductRepository"/>.
/// </summary>
internal sealed class ProductRepository(ConstructionErpDbContext dbContext) : IProductRepository
{
    public async Task<PagedResult<ProductResponse>> SearchAsync(
        ProductSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = dbContext.Products.AsNoTracking();

        if (!criteria.IncludeArchived)
        {
            query = query.Where(product => !product.IsArchived);
        }

        if (criteria.BaseUnitOfMeasureId is { } baseUnitOfMeasureId)
        {
            query = query.Where(product => product.BaseUnitOfMeasureId == baseUnitOfMeasureId);
        }

        if (!string.IsNullOrWhiteSpace(criteria.Search))
        {
            // ILIKE is PostgreSQL's case-insensitive LIKE. Escaping keeps a literal '%' or '_'
            // in the search term from turning into a wildcard.
            var pattern = $"%{Like.Escape(criteria.Search.Trim())}%";

            query = query.Where(product =>
                EF.Functions.ILike(product.Code, pattern, Like.EscapeCharacter)
                || EF.Functions.ILike(product.Name, pattern, Like.EscapeCharacter)
                || (product.Barcode != null
                    && EF.Functions.ILike(product.Barcode, pattern, Like.EscapeCharacter)));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await ToResponses(query.OrderBy(product => product.NormalizedCode))
            .Skip(criteria.Pagination.Skip)
            .Take(criteria.Pagination.PageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<ProductResponse>(
            items,
            criteria.Pagination.Page,
            criteria.Pagination.PageSize,
            totalCount);
    }

    public async Task<ProductResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        await ToResponses(dbContext.Products.AsNoTracking().Where(product => product.Id == id))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<ProductEntity?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        await dbContext.Products.FirstOrDefaultAsync(product => product.Id == id, cancellationToken);

    public async Task<bool> CodeExistsAsync(
        string code,
        Guid? excludedProductId = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedCode = ProductEntity.NormalizeCode(code);

        // Matches the unique index on NormalizedCode, so the check is an index seek and asks
        // exactly the question the database will answer again when the row is written.
        return await dbContext.Products.AnyAsync(
            product => product.NormalizedCode == normalizedCode
                       && (excludedProductId == null || product.Id != excludedProductId),
            cancellationToken);
    }

    public async Task<Guid?> FindIdByCodeAsync(
        string code,
        CancellationToken cancellationToken = default)
    {
        var normalizedCode = ProductEntity.NormalizeCode(code);

        return await dbContext.Products.AsNoTracking()
            .Where(product => product.NormalizedCode == normalizedCode)
            .Select(product => (Guid?)product.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public void Add(ProductEntity product) => dbContext.Products.Add(product);

    public async Task SaveCreateAsync(
        ProductEntity product,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await LockUnitAsync(product.BaseUnitOfMeasureId, cancellationToken);
        await EnsureUnitIsActiveAsync(product.BaseUnitOfMeasureId, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task SaveUpdateAsync(
        ProductEntity product,
        Guid previousBaseUnitOfMeasureId,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "Products" WHERE "Id" = {product.Id} FOR UPDATE""",
            cancellationToken);
        await LockUnitAsync(product.BaseUnitOfMeasureId, cancellationToken);
        await EnsureUnitIsActiveAsync(product.BaseUnitOfMeasureId, cancellationToken);

        if (product.BaseUnitOfMeasureId != previousBaseUnitOfMeasureId
            && await dbContext.StockMovements.AsNoTracking().AnyAsync(
                movement => movement.ProductId == product.Id,
                cancellationToken))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.BaseUnitLocked,
                "İlk stok hareketinden sonra ürünün temel ölçü birimi değiştirilemez.");
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task SaveArchiveAsync(
        ProductEntity product,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "Products" WHERE "Id" = {product.Id} FOR UPDATE""",
            cancellationToken);
        var onHand = await dbContext.StockMovements.AsNoTracking()
            .Where(movement => movement.ProductId == product.Id)
            .SumAsync(movement => movement.SignedQuantity, cancellationToken);
        if (onHand != 0m)
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.NonZeroStock,
                "Stok miktarı sıfır olmayan ürün arşivlenemez.");
        }

        var hasOpenDraft = await dbContext.StockDocuments.AsNoTracking()
            .Where(document => document.Status == StockDocumentStatus.Draft)
            .SelectMany(document => document.Lines)
            .AnyAsync(line => line.ProductId == product.Id, cancellationToken);
        if (hasOpenDraft)
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.OpenStockDocument,
                "Açık taslak stok belgesi olan ürün arşivlenemez.");
        }

        if (await dbContext.GoodsReceipts.AsNoTracking()
                .Where(receipt => receipt.Status == PurchasingDocumentStatus.Draft)
                .SelectMany(receipt => receipt.Lines)
                .AnyAsync(line => line.ProductId == product.Id, cancellationToken))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.OpenGoodsReceipt,
                "Açık taslak mal kabulü olan ürün arşivlenemez.");
        }

        if (await dbContext.SupplierReturns.AsNoTracking()
                .Where(supplierReturn => supplierReturn.Status == PurchasingDocumentStatus.Draft)
                .SelectMany(supplierReturn => supplierReturn.Lines)
                .AnyAsync(line => line.ProductId == product.Id, cancellationToken))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.OpenSupplierReturn,
                "Açık taslak tedarikçi iadesi olan ürün arşivlenemez.");
        }

        if (await dbContext.ProjectMaterialIssues.AsNoTracking()
                .Where(issue => issue.Status == ProjectMaterialDocumentStatus.Draft)
                .SelectMany(issue => issue.Lines)
                .AnyAsync(line => line.ProductId == product.Id, cancellationToken))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.OpenProjectIssue,
                "Açık proje malzeme çıkışı kaydı bu kaydın arşivlenmesini engelliyor.");
        }

        if (await dbContext.ProjectMaterialReturns.AsNoTracking()
                .Where(item => item.Status == ProjectMaterialDocumentStatus.Draft)
                .SelectMany(item => item.Lines)
                .AnyAsync(line => line.ProductId == product.Id, cancellationToken))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.OpenProjectReturn,
                "Açık proje malzeme iadesi bu kaydın arşivlenmesini engelliyor.");
        }

        if (await dbContext.MaterialSales.AsNoTracking()
                .Where(item => item.Status == SalesDocumentStatus.Draft)
                .SelectMany(item => item.Lines)
                .AnyAsync(line => line.ProductId == product.Id, cancellationToken))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.OpenMaterialSale,
                "Açık taslak malzeme satışı olan ürün arşivlenemez.");
        }

        if (await dbContext.CustomerReturns.AsNoTracking()
                .Where(item => item.Status == SalesDocumentStatus.Draft)
                .SelectMany(item => item.Lines)
                .AnyAsync(line => line.ProductId == product.Id, cancellationToken))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.OpenCustomerReturn,
                "Açık taslak müşteri iadesi olan ürün arşivlenemez.");
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);

    private Task<int> LockUnitAsync(Guid unitId, CancellationToken cancellationToken) =>
        dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "UnitsOfMeasure" WHERE "Id" = {unitId} FOR SHARE""",
            cancellationToken);

    private async Task EnsureUnitIsActiveAsync(Guid unitId, CancellationToken cancellationToken)
    {
        var active = await dbContext.UnitsOfMeasure.AsNoTracking()
            .AnyAsync(unit => unit.Id == unitId && !unit.IsArchived, cancellationToken);
        if (!active)
        {
            throw new InventoryOperationException(
                OperationErrorKind.Validation,
                InventoryErrorCodes.ArchivedUnit,
                "Arşivlenmiş ölçü birimi ürüne atanamaz.");
        }
    }

    /// <summary>
    /// Projects to the response shape and resolves the base unit's code with a correlated
    /// subquery, so a page of products is still a single round trip.
    /// </summary>
    private IQueryable<ProductResponse> ToResponses(IQueryable<ProductEntity> query) =>
        query.Select(product => new ProductResponse(
            product.Id,
            product.Code,
            product.Name,
            product.BaseUnitOfMeasureId,
            dbContext.UnitsOfMeasure
                .Where(unitOfMeasure => unitOfMeasure.Id == product.BaseUnitOfMeasureId)
                .Select(unitOfMeasure => unitOfMeasure.Code)
                .FirstOrDefault(),
            product.Barcode,
            product.IsArchived,
            product.CreatedAtUtc,
            product.UpdatedAtUtc));
}
