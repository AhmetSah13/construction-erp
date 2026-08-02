using ConstructionERP.Application.Common;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ConstructionERP.Infrastructure.Persistence.Inventory;

internal sealed class StockMovementRepository(ConstructionErpDbContext dbContext)
    : IStockMovementRepository
{
    public async Task<PagedResult<StockMovementResponse>> SearchAsync(
        StockMovementSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = dbContext.StockMovements.AsNoTracking();
        if (criteria.ProductId is { } productId)
        {
            query = query.Where(movement => movement.ProductId == productId);
        }

        if (criteria.WarehouseId is { } warehouseId)
        {
            query = query.Where(movement => movement.WarehouseId == warehouseId);
        }

        if (criteria.PostedFromUtc is { } from)
        {
            query = query.Where(movement => movement.PostedAtUtc >= from);
        }

        if (criteria.PostedToUtc is { } to)
        {
            query = query.Where(movement => movement.PostedAtUtc <= to);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await Responses(query
                .OrderByDescending(movement => movement.PostedAtUtc)
                .ThenByDescending(movement => movement.Id))
            .Skip(criteria.Pagination.Skip)
            .Take(criteria.Pagination.PageSize)
            .ToListAsync(cancellationToken);

        return new(items, criteria.Pagination.Page, criteria.Pagination.PageSize, totalCount);
    }

    public async Task<IReadOnlyList<StockOnHandResponse>> GetOnHandAsync(
        StockSummaryCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var movements = dbContext.StockMovements.AsNoTracking();
        if (criteria.ProductId is { } productId)
        {
            movements = movements.Where(movement => movement.ProductId == productId);
        }

        if (criteria.WarehouseId is { } warehouseId)
        {
            movements = movements.Where(movement => movement.WarehouseId == warehouseId);
        }

        if (criteria.AsOfUtc is { } asOfUtc)
        {
            movements = movements.Where(movement => movement.PostedAtUtc <= asOfUtc);
        }

        var summaries = movements
            .GroupBy(movement => new
            {
                movement.ProductId,
                movement.UnitOfMeasureId,
                movement.WarehouseId,
            })
            .Select(group => new
            {
                group.Key.ProductId,
                group.Key.UnitOfMeasureId,
                group.Key.WarehouseId,
                OnHandQuantity = group.Sum(movement => movement.SignedQuantity),
            });

        if (!criteria.IncludeZero)
        {
            summaries = summaries.Where(summary => summary.OnHandQuantity != 0m);
        }

        return await summaries
            .OrderBy(summary => dbContext.Products
                .Where(product => product.Id == summary.ProductId)
                .Select(product => product.NormalizedCode)
                .First())
            .ThenBy(summary => dbContext.Warehouses
                .Where(warehouse => warehouse.Id == summary.WarehouseId)
                .Select(warehouse => warehouse.NormalizedCode)
                .First())
            .Select(summary => new StockOnHandResponse(
                summary.ProductId,
                dbContext.Products.Where(product => product.Id == summary.ProductId)
                    .Select(product => product.Code).First(),
                dbContext.Products.Where(product => product.Id == summary.ProductId)
                    .Select(product => product.Name).First(),
                summary.UnitOfMeasureId,
                dbContext.UnitsOfMeasure.Where(unit => unit.Id == summary.UnitOfMeasureId)
                    .Select(unit => unit.Code).First(),
                dbContext.UnitsOfMeasure.Where(unit => unit.Id == summary.UnitOfMeasureId)
                    .Select(unit => unit.QuantityScale).First(),
                summary.WarehouseId,
                dbContext.Warehouses.Where(warehouse => warehouse.Id == summary.WarehouseId)
                    .Select(warehouse => warehouse.Code).First(),
                dbContext.Warehouses.Where(warehouse => warehouse.Id == summary.WarehouseId)
                    .Select(warehouse => warehouse.Name).First(),
                summary.OnHandQuantity))
            .ToListAsync(cancellationToken);
    }

    public Task<StockMovement?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        dbContext.StockMovements.AsNoTracking()
            .FirstOrDefaultAsync(movement => movement.Id == id, cancellationToken);

    public async Task PostAsync(
        IReadOnlyCollection<StockMovement> movements,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(movements);
        if (movements.Count == 0)
        {
            throw new ArgumentException("At least one stock movement is required.", nameof(movements));
        }

        if (movements.Select(movement => movement.Id).Distinct().Count() != movements.Count)
        {
            throw Conflict(
                InventoryErrorCodes.DuplicateSource,
                "Aynı stok hareketi bir işlemde birden fazla kez kullanılamaz.");
        }

        var ownsTransaction = dbContext.Database.CurrentTransaction is null;
        var transaction = ownsTransaction
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        var productIds = movements.Select(movement => movement.ProductId).Distinct().Order().ToArray();
        var unitIds = movements.Select(movement => movement.UnitOfMeasureId).Distinct().Order().ToArray();
        var warehouseIds = movements.Select(movement => movement.WarehouseId).Distinct().Order().ToArray();

        foreach (var productId in productIds)
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""SELECT 1 FROM "Products" WHERE "Id" = {productId} FOR SHARE""",
                cancellationToken);
        }

        foreach (var unitId in unitIds)
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""SELECT 1 FROM "UnitsOfMeasure" WHERE "Id" = {unitId} FOR SHARE""",
                cancellationToken);
        }

        foreach (var warehouseId in warehouseIds)
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""SELECT 1 FROM "Warehouses" WHERE "Id" = {warehouseId} FOR SHARE""",
                cancellationToken);
        }

        var products = await dbContext.Products.AsNoTracking()
            .Where(product => productIds.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, cancellationToken);
        var units = await dbContext.UnitsOfMeasure.AsNoTracking()
            .Where(unit => unitIds.Contains(unit.Id))
            .ToDictionaryAsync(unit => unit.Id, cancellationToken);
        var warehouses = await dbContext.Warehouses.AsNoTracking()
            .Where(warehouse => warehouseIds.Contains(warehouse.Id))
            .ToDictionaryAsync(warehouse => warehouse.Id, cancellationToken);

        ValidateMastersAndQuantities(movements, products, units, warehouses);

        var pairs = movements
            .Select(movement => (movement.ProductId, movement.WarehouseId))
            .Distinct()
            .OrderBy(pair => pair.ProductId)
            .ThenBy(pair => pair.WarehouseId)
            .ToArray();

        foreach (var pair in pairs)
        {
            var lockKey = $"{pair.ProductId:N}:{pair.WarehouseId:N}";
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))""",
                cancellationToken);
        }

        await ValidateReversalsAsync(movements, cancellationToken);

        foreach (var pair in pairs)
        {
            var current = await dbContext.StockMovements.AsNoTracking()
                .Where(movement => movement.ProductId == pair.ProductId
                                   && movement.WarehouseId == pair.WarehouseId)
                .SumAsync(movement => movement.SignedQuantity, cancellationToken);
            var change = movements
                .Where(movement => movement.ProductId == pair.ProductId
                                   && movement.WarehouseId == pair.WarehouseId)
                .Sum(movement => movement.SignedQuantity);

            if (current + change < 0m)
            {
                var unitCode = units[movements.First(movement =>
                    movement.ProductId == pair.ProductId
                    && movement.WarehouseId == pair.WarehouseId).UnitOfMeasureId].Code;
                throw Conflict(
                    InventoryErrorCodes.InsufficientStock,
                    $"Yetersiz stok. Kullanılabilir miktar: {current} {unitCode}.");
            }
        }

        dbContext.StockMovements.AddRange(movements);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException postgres)
        {
            if (postgres.ConstraintName == "UX_StockMovements_Source")
            {
                throw Conflict(
                    InventoryErrorCodes.DuplicateSource,
                    "Bu kaynak için stok hareketi zaten oluşturulmuş.");
            }

            if (postgres.ConstraintName == "UX_StockMovements_ReversalOfStockMovementId")
            {
                throw Conflict(
                    InventoryErrorCodes.InvalidLifecycle,
                    "Bu stok hareketi daha önce ters çevrilmiş.");
            }

            throw;
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    private static void ValidateMastersAndQuantities(
        IEnumerable<StockMovement> movements,
        Dictionary<Guid, Product> products,
        Dictionary<Guid, UnitOfMeasure> units,
        Dictionary<Guid, Warehouse> warehouses)
    {
        foreach (var movement in movements)
        {
            if (!products.TryGetValue(movement.ProductId, out var product) || product.IsArchived)
            {
                throw Conflict(
                    InventoryErrorCodes.ArchivedProduct,
                    "Arşivlenmiş ürün için stok hareketi oluşturulamaz.");
            }

            if (!units.TryGetValue(movement.UnitOfMeasureId, out var unit) || unit.IsArchived)
            {
                throw Conflict(
                    InventoryErrorCodes.ArchivedUnit,
                    "Arşivlenmiş ölçü birimi için stok hareketi oluşturulamaz.");
            }

            if (!warehouses.TryGetValue(movement.WarehouseId, out var warehouse)
                || warehouse.IsArchived)
            {
                throw Conflict(
                    InventoryErrorCodes.ArchivedWarehouse,
                    "Arşivlenmiş depo için stok hareketi oluşturulamaz.");
            }

            if (product.BaseUnitOfMeasureId != unit.Id)
            {
                throw Conflict(
                    InventoryErrorCodes.InvalidLifecycle,
                    "Stok hareketinin ölçü birimi ürünün temel ölçü birimiyle eşleşmiyor.");
            }

            try
            {
                StockMovement.ValidateQuantity(Math.Abs(movement.SignedQuantity), unit.QuantityScale);
            }
            catch (Domain.Common.DomainRuleViolationException)
            {
                throw new InventoryOperationException(
                    OperationErrorKind.Validation,
                    InventoryErrorCodes.InvalidQuantityPrecision,
                    "Miktar, ölçü biriminin izin verdiği ondalık basamak sayısını aşıyor.");
            }
        }
    }

    private async Task ValidateReversalsAsync(
        IReadOnlyCollection<StockMovement> movements,
        CancellationToken cancellationToken)
    {
        var reversals = movements.Where(movement => movement.IsReversal).ToArray();
        var originalIds = reversals.Select(movement => movement.ReversalOfStockMovementId!.Value).ToArray();

        if (originalIds.Distinct().Count() != originalIds.Length)
        {
            throw Conflict(
                InventoryErrorCodes.InvalidLifecycle,
                "Bir stok hareketi için yalnızca bir ters hareket oluşturulabilir.");
        }

        foreach (var originalId in originalIds.Order())
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""SELECT 1 FROM "StockMovements" WHERE "Id" = {originalId} FOR UPDATE""",
                cancellationToken);
        }

        var originals = await dbContext.StockMovements.AsNoTracking()
            .Where(movement => originalIds.Contains(movement.Id))
            .ToDictionaryAsync(movement => movement.Id, cancellationToken);

        foreach (var reversal in reversals)
        {
            if (!originals.TryGetValue(reversal.ReversalOfStockMovementId!.Value, out var original)
                || original.IsReversal
                || original.Kind == StockMovementKind.Reversal
                || reversal.Kind != StockMovementKind.Reversal
                || reversal.ProductId != original.ProductId
                || reversal.UnitOfMeasureId != original.UnitOfMeasureId
                || reversal.WarehouseId != original.WarehouseId
                || reversal.SignedQuantity != -original.SignedQuantity)
            {
                throw Conflict(
                    InventoryErrorCodes.InvalidLifecycle,
                    "Stok ters hareketi özgün hareketle eşleşmiyor.");
            }

            if (await dbContext.StockMovements.AsNoTracking().AnyAsync(
                    movement => movement.ReversalOfStockMovementId == original.Id,
                    cancellationToken))
            {
                throw Conflict(
                    InventoryErrorCodes.InvalidLifecycle,
                    "Bu stok hareketi daha önce ters çevrilmiş.");
            }
        }
    }

    private IQueryable<StockMovementResponse> Responses(IQueryable<StockMovement> query) =>
        query.Select(movement => new StockMovementResponse(
            movement.Id,
            movement.ProductId,
            dbContext.Products.Where(product => product.Id == movement.ProductId)
                .Select(product => product.Code).First(),
            dbContext.Products.Where(product => product.Id == movement.ProductId)
                .Select(product => product.Name).First(),
            movement.UnitOfMeasureId,
            dbContext.UnitsOfMeasure.Where(unit => unit.Id == movement.UnitOfMeasureId)
                .Select(unit => unit.Code).First(),
            movement.WarehouseId,
            dbContext.Warehouses.Where(warehouse => warehouse.Id == movement.WarehouseId)
                .Select(warehouse => warehouse.Code).First(),
            dbContext.Warehouses.Where(warehouse => warehouse.Id == movement.WarehouseId)
                .Select(warehouse => warehouse.Name).First(),
            movement.SignedQuantity,
            movement.Kind,
            movement.SourceType,
            movement.SourceDocumentId,
            movement.SourceLineId,
            movement.SourceLeg,
            movement.DocumentDate,
            movement.PostedAtUtc,
            movement.ReversalOfStockMovementId));

    private static InventoryOperationException Conflict(string code, string message) =>
        new(OperationErrorKind.Conflict, code, message);
}
