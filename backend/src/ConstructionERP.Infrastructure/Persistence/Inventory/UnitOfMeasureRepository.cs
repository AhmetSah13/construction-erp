using ConstructionERP.Application.Common;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using UnitOfMeasureEntity = ConstructionERP.Domain.Inventory.UnitOfMeasure;

namespace ConstructionERP.Infrastructure.Persistence.Inventory;

/// <summary>
/// The Entity Framework Core implementation of <see cref="IUnitOfMeasureRepository"/>.
/// </summary>
internal sealed class UnitOfMeasureRepository(ConstructionErpDbContext dbContext) : IUnitOfMeasureRepository
{
    public async Task<PagedResult<UnitOfMeasureResponse>> SearchAsync(
        UnitOfMeasureSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = dbContext.UnitsOfMeasure.AsNoTracking();

        if (!criteria.IncludeArchived)
        {
            query = query.Where(unitOfMeasure => !unitOfMeasure.IsArchived);
        }

        if (!string.IsNullOrWhiteSpace(criteria.Search))
        {
            // ILIKE is PostgreSQL's case-insensitive LIKE. Escaping keeps a literal '%' or '_'
            // in the search term from turning into a wildcard.
            var pattern = $"%{Like.Escape(criteria.Search.Trim())}%";

            query = query.Where(unitOfMeasure =>
                EF.Functions.ILike(unitOfMeasure.Code, pattern, Like.EscapeCharacter)
                || EF.Functions.ILike(unitOfMeasure.Name, pattern, Like.EscapeCharacter));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await ToResponses(query.OrderBy(unitOfMeasure => unitOfMeasure.NormalizedCode))
            .Skip(criteria.Pagination.Skip)
            .Take(criteria.Pagination.PageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<UnitOfMeasureResponse>(
            items,
            criteria.Pagination.Page,
            criteria.Pagination.PageSize,
            totalCount);
    }

    public async Task<UnitOfMeasureResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        await ToResponses(dbContext.UnitsOfMeasure.AsNoTracking().Where(unitOfMeasure => unitOfMeasure.Id == id))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<UnitOfMeasureEntity?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        await dbContext.UnitsOfMeasure.FirstOrDefaultAsync(
            unitOfMeasure => unitOfMeasure.Id == id,
            cancellationToken);

    public async Task<bool> CodeExistsAsync(
        string code,
        Guid? excludedUnitOfMeasureId = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedCode = UnitOfMeasureEntity.NormalizeCode(code);

        // Matches the unique index on NormalizedCode, so the check is an index seek and asks
        // exactly the question the database will answer again when the row is written.
        return await dbContext.UnitsOfMeasure.AnyAsync(
            unitOfMeasure => unitOfMeasure.NormalizedCode == normalizedCode
                              && (excludedUnitOfMeasureId == null
                                  || unitOfMeasure.Id != excludedUnitOfMeasureId),
            cancellationToken);
    }

    public async Task<Guid?> FindIdByCodeAsync(
        string code,
        CancellationToken cancellationToken = default)
    {
        var normalizedCode = UnitOfMeasureEntity.NormalizeCode(code);

        return await dbContext.UnitsOfMeasure.AsNoTracking()
            .Where(unitOfMeasure => unitOfMeasure.NormalizedCode == normalizedCode)
            .Select(unitOfMeasure => (Guid?)unitOfMeasure.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public void Add(UnitOfMeasureEntity unitOfMeasure) => dbContext.UnitsOfMeasure.Add(unitOfMeasure);

    public async Task SaveUpdateAsync(
        UnitOfMeasureEntity unitOfMeasure,
        int previousQuantityScale,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "UnitsOfMeasure" WHERE "Id" = {unitOfMeasure.Id} FOR UPDATE""",
            cancellationToken);

        if (unitOfMeasure.QuantityScale != previousQuantityScale
            && await dbContext.StockMovements.AsNoTracking().AnyAsync(
                movement => movement.UnitOfMeasureId == unitOfMeasure.Id,
                cancellationToken))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.QuantityScaleLocked,
                "Bu ölçü birimi stok hareketlerinde kullanıldığı için miktar hassasiyeti değiştirilemez.");
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task SaveArchiveAsync(
        UnitOfMeasureEntity unitOfMeasure,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "UnitsOfMeasure" WHERE "Id" = {unitOfMeasure.Id} FOR UPDATE""",
            cancellationToken);
        if (await dbContext.Products.AsNoTracking().AnyAsync(
                product => product.BaseUnitOfMeasureId == unitOfMeasure.Id && !product.IsArchived,
                cancellationToken))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.UnitInUse,
                "Aktif bir ürünün temel birimi olan ölçü birimi arşivlenemez.");
        }


        if (await dbContext.GoodsReceipts.AsNoTracking()
                .Where(receipt => receipt.Status == PurchasingDocumentStatus.Draft)
                .SelectMany(receipt => receipt.Lines)
                .AnyAsync(line => line.UnitOfMeasureId == unitOfMeasure.Id, cancellationToken))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.OpenGoodsReceipt,
                "Açık taslak mal kabulünde kullanılan ölçü birimi arşivlenemez.");
        }

        if (await dbContext.SupplierReturns.AsNoTracking()
                .Where(supplierReturn => supplierReturn.Status == PurchasingDocumentStatus.Draft)
                .SelectMany(supplierReturn => supplierReturn.Lines)
                .AnyAsync(line => line.UnitOfMeasureId == unitOfMeasure.Id, cancellationToken))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.OpenSupplierReturn,
                "Açık taslak tedarikçi iadesinde kullanılan ölçü birimi arşivlenemez.");
        }

        if (await dbContext.ProjectMaterialIssues.AsNoTracking()
                .Where(issue => issue.Status == ProjectMaterialDocumentStatus.Draft)
                .SelectMany(issue => issue.Lines)
                .AnyAsync(line => line.UnitOfMeasureId == unitOfMeasure.Id, cancellationToken))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.OpenProjectIssue,
                "Açık proje malzeme çıkışı kaydı bu kaydın arşivlenmesini engelliyor.");
        }

        if (await dbContext.ProjectMaterialReturns.AsNoTracking()
                .Where(item => item.Status == ProjectMaterialDocumentStatus.Draft)
                .SelectMany(item => item.Lines)
                .AnyAsync(line => line.UnitOfMeasureId == unitOfMeasure.Id, cancellationToken))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.OpenProjectReturn,
                "Açık proje malzeme iadesi bu kaydın arşivlenmesini engelliyor.");
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);

    private static IQueryable<UnitOfMeasureResponse> ToResponses(IQueryable<UnitOfMeasureEntity> query) =>
        query.Select(unitOfMeasure => new UnitOfMeasureResponse(
            unitOfMeasure.Id,
            unitOfMeasure.Code,
            unitOfMeasure.Name,
            unitOfMeasure.QuantityScale,
            unitOfMeasure.IsArchived,
            unitOfMeasure.CreatedAtUtc,
            unitOfMeasure.UpdatedAtUtc));
}
