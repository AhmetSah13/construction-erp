using ConstructionERP.Application.Common;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using WarehouseEntity = ConstructionERP.Domain.Inventory.Warehouse;

namespace ConstructionERP.Infrastructure.Persistence.Inventory;

/// <summary>
/// The Entity Framework Core implementation of <see cref="IWarehouseRepository"/>.
/// </summary>
internal sealed class WarehouseRepository(ConstructionErpDbContext dbContext) : IWarehouseRepository
{
    public async Task<PagedResult<WarehouseResponse>> SearchAsync(
        WarehouseSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = dbContext.Warehouses.AsNoTracking();

        if (!criteria.IncludeArchived)
        {
            query = query.Where(warehouse => !warehouse.IsArchived);
        }

        if (!string.IsNullOrWhiteSpace(criteria.Search))
        {
            // ILIKE is PostgreSQL's case-insensitive LIKE. Escaping keeps a literal '%' or '_'
            // in the search term from turning into a wildcard.
            var pattern = $"%{Like.Escape(criteria.Search.Trim())}%";

            query = query.Where(warehouse =>
                EF.Functions.ILike(warehouse.Code, pattern, Like.EscapeCharacter)
                || EF.Functions.ILike(warehouse.Name, pattern, Like.EscapeCharacter));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await ToResponses(query.OrderBy(warehouse => warehouse.NormalizedCode))
            .Skip(criteria.Pagination.Skip)
            .Take(criteria.Pagination.PageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<WarehouseResponse>(
            items,
            criteria.Pagination.Page,
            criteria.Pagination.PageSize,
            totalCount);
    }

    public async Task<WarehouseResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        await ToResponses(dbContext.Warehouses.AsNoTracking().Where(warehouse => warehouse.Id == id))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<WarehouseEntity?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        await dbContext.Warehouses.FirstOrDefaultAsync(warehouse => warehouse.Id == id, cancellationToken);

    public async Task<bool> CodeExistsAsync(
        string code,
        Guid? excludedWarehouseId = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedCode = WarehouseEntity.NormalizeCode(code);

        // Matches the unique index on NormalizedCode, so the check is an index seek and asks
        // exactly the question the database will answer again when the row is written.
        return await dbContext.Warehouses.AnyAsync(
            warehouse => warehouse.NormalizedCode == normalizedCode
                         && (excludedWarehouseId == null || warehouse.Id != excludedWarehouseId),
            cancellationToken);
    }

    public async Task<Guid?> FindIdByCodeAsync(
        string code,
        CancellationToken cancellationToken = default)
    {
        var normalizedCode = WarehouseEntity.NormalizeCode(code);

        return await dbContext.Warehouses.AsNoTracking()
            .Where(warehouse => warehouse.NormalizedCode == normalizedCode)
            .Select(warehouse => (Guid?)warehouse.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public void Add(WarehouseEntity warehouse) => dbContext.Warehouses.Add(warehouse);

    public async Task SaveArchiveAsync(
        WarehouseEntity warehouse,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "Warehouses" WHERE "Id" = {warehouse.Id} FOR UPDATE""",
            cancellationToken);

        var activeCount = await dbContext.Warehouses.AsNoTracking()
            .CountAsync(candidate => !candidate.IsArchived, cancellationToken);
        if (activeCount <= 1)
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.LastActiveWarehouse,
                "Son aktif depo arşivlenemez.");
        }

        var onHand = await dbContext.StockMovements.AsNoTracking()
            .Where(movement => movement.WarehouseId == warehouse.Id)
            .SumAsync(movement => movement.SignedQuantity, cancellationToken);
        if (onHand != 0m)
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.NonZeroStock,
                "Stok miktarı sıfır olmayan depo arşivlenemez.");
        }

        var hasOpenDraft = await dbContext.StockDocuments.AsNoTracking()
            .Where(document => document.Status == Domain.Inventory.StockDocumentStatus.Draft)
            .SelectMany(document => document.Lines)
            .AnyAsync(line => line.WarehouseId == warehouse.Id, cancellationToken);
        if (hasOpenDraft)
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.OpenStockDocument,
                "Açık taslak stok belgesi olan depo arşivlenemez.");
        }


        if (await dbContext.GoodsReceipts.AsNoTracking().AnyAsync(receipt =>
                receipt.Status == PurchasingDocumentStatus.Draft
                && receipt.WarehouseId == warehouse.Id, cancellationToken))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.OpenGoodsReceipt,
                "Açık taslak mal kabulü olan depo arşivlenemez.");
        }

        if (await dbContext.SupplierReturns.AsNoTracking().AnyAsync(supplierReturn =>
                supplierReturn.Status == PurchasingDocumentStatus.Draft
                && supplierReturn.WarehouseId == warehouse.Id, cancellationToken))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.OpenSupplierReturn,
                "Açık taslak tedarikçi iadesi olan depo arşivlenemez.");
        }

        if (await dbContext.ProjectMaterialIssues.AsNoTracking().AnyAsync(issue =>
                issue.Status == ProjectMaterialDocumentStatus.Draft
                && issue.WarehouseId == warehouse.Id, cancellationToken))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.OpenProjectIssue,
                "Açık proje malzeme çıkışı kaydı bu kaydın arşivlenmesini engelliyor.");
        }

        if (await dbContext.ProjectMaterialReturns.AsNoTracking().AnyAsync(item =>
                item.Status == ProjectMaterialDocumentStatus.Draft
                && item.WarehouseId == warehouse.Id, cancellationToken))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.OpenProjectReturn,
                "Açık proje malzeme iadesi bu kaydın arşivlenmesini engelliyor.");
        }

        if (await dbContext.MaterialSales.AsNoTracking().AnyAsync(item =>
                item.Status == SalesDocumentStatus.Draft
                && item.WarehouseId == warehouse.Id, cancellationToken))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.OpenMaterialSale,
                "Açık taslak malzeme satışı olan depo arşivlenemez.");
        }

        if (await dbContext.CustomerReturns.AsNoTracking().AnyAsync(item =>
                item.Status == SalesDocumentStatus.Draft
                && item.WarehouseId == warehouse.Id, cancellationToken))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.OpenCustomerReturn,
                "Açık taslak müşteri iadesi olan depo arşivlenemez.");
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);

    private static IQueryable<WarehouseResponse> ToResponses(IQueryable<WarehouseEntity> query) =>
        query.Select(warehouse => new WarehouseResponse(
            warehouse.Id,
            warehouse.Code,
            warehouse.Name,
            warehouse.IsArchived,
            warehouse.CreatedAtUtc,
            warehouse.UpdatedAtUtc));
}
