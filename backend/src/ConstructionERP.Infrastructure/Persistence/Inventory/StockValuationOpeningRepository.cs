using ConstructionERP.Application.Common;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ConstructionERP.Infrastructure.Persistence.Inventory;

/// <summary>
/// EF Core persistence for the valuation cutover.
/// </summary>
/// <remarks>
/// <para>
/// Posting and reversal take the global valuation lock <em>exclusively</em> and first, so no
/// ordinary stock write can be in flight while the cutover decides what to value. Under that lock
/// the pair set and its quantities are stable, which is why no per-pair advisory lock is needed
/// here (ADR-011 INV-06 section 10).
/// </para>
/// <para>
/// <c>UX_StockValuationOpenings_ActivePosted</c>, a unique index over a constant expression
/// filtered to Posted rows, is the final barrier behind the lifecycle checks: two concurrent posts
/// cannot both activate valuation (invariant I9).
/// </para>
/// </remarks>
internal sealed class StockValuationOpeningRepository(ConstructionErpDbContext dbContext)
    : IStockValuationOpeningRepository
{
    public async Task<PagedResult<StockValuationOpeningResponse>> SearchAsync(
        StockValuationOpeningSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = dbContext.StockValuationOpenings.AsNoTracking();
        if (criteria.Status is { } status)
        {
            query = query.Where(opening => opening.Status == status);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await ToResponses(query
                .OrderByDescending(opening => opening.CreatedAtUtc))
            .Skip(criteria.Pagination.Skip)
            .Take(criteria.Pagination.PageSize)
            .ToListAsync(cancellationToken);

        return new(items, criteria.Pagination.Page, criteria.Pagination.PageSize, totalCount);
    }

    public Task<StockValuationOpeningResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        ToResponses(dbContext.StockValuationOpenings.AsNoTracking()
                .Where(opening => opening.Id == id))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<StockValuationOpening?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        dbContext.StockValuationOpenings.Include(opening => opening.Lines)
            .FirstOrDefaultAsync(opening => opening.Id == id, cancellationToken);

    public Task<bool> DocumentNumberExistsAsync(
        string documentNumber,
        CancellationToken cancellationToken = default) =>
        dbContext.StockValuationOpenings.AnyAsync(
            opening => opening.DocumentNumber == documentNumber, cancellationToken);

    public async Task<StockValuationStatusResponse> GetStatusAsync(
        CancellationToken cancellationToken = default)
    {
        var active = await dbContext.StockValuationOpenings.AsNoTracking()
            .Where(opening => opening.Status == StockDocumentStatus.Posted)
            .Select(opening => new
            {
                opening.Id,
                opening.DocumentNumber,
                opening.PostedAtUtc,
            })
            .FirstOrDefaultAsync(cancellationToken);

        return active is null
            ? new StockValuationStatusResponse(false, null, null, null)
            : new StockValuationStatusResponse(
                true, active.Id, active.DocumentNumber, active.PostedAtUtc);
    }

    public async Task<IReadOnlyList<StockValuationCoverageResponse>> GetCoverageAsync(
        CancellationToken cancellationToken = default)
    {
        var pairs = await OnHandPairsAsync(cancellationToken);
        if (pairs.Count == 0)
        {
            return [];
        }

        var productIds = pairs.Select(pair => pair.ProductId).Distinct().ToArray();
        var unitIds = pairs.Select(pair => pair.UnitOfMeasureId).Distinct().ToArray();
        var warehouseIds = pairs.Select(pair => pair.WarehouseId).Distinct().ToArray();

        var products = await dbContext.Products.AsNoTracking()
            .Where(product => productIds.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, cancellationToken);
        var units = await dbContext.UnitsOfMeasure.AsNoTracking()
            .Where(unit => unitIds.Contains(unit.Id))
            .ToDictionaryAsync(unit => unit.Id, cancellationToken);
        var warehouses = await dbContext.Warehouses.AsNoTracking()
            .Where(warehouse => warehouseIds.Contains(warehouse.Id))
            .ToDictionaryAsync(warehouse => warehouse.Id, cancellationToken);

        // The most recent posted purchase price per pair, offered for the operator to confirm or
        // replace. Advisory display data only: nothing turns it into a posted cost unless a human
        // submits it, which is the line between prefilling and fabricating.
        var purchases = await dbContext.GoodsReceipts.AsNoTracking()
            .Where(receipt => receipt.Status == PurchasingDocumentStatus.Posted
                              && warehouseIds.Contains(receipt.WarehouseId))
            .SelectMany(
                receipt => receipt.Lines,
                (receipt, line) => new
                {
                    line.ProductId,
                    receipt.WarehouseId,
                    receipt.PostedAtUtc,
                    line.UnitPrice,
                })
            .Where(line => productIds.Contains(line.ProductId))
            .ToListAsync(cancellationToken);

        var suggestions = purchases
            .GroupBy(line => (line.ProductId, line.WarehouseId))
            .ToDictionary(
                group => group.Key,
                group => group.OrderByDescending(line => line.PostedAtUtc)
                    .First().UnitPrice);

        return pairs
            .Select(pair => new StockValuationCoverageResponse(
                pair.ProductId,
                products[pair.ProductId].Code,
                products[pair.ProductId].Name,
                pair.UnitOfMeasureId,
                units[pair.UnitOfMeasureId].Code,
                units[pair.UnitOfMeasureId].QuantityScale,
                pair.WarehouseId,
                warehouses[pair.WarehouseId].Code,
                warehouses[pair.WarehouseId].Name,
                pair.OnHandQuantity,
                suggestions.TryGetValue((pair.ProductId, pair.WarehouseId), out var suggested)
                    ? suggested
                    : null))
            .OrderBy(item => item.ProductCode, StringComparer.Ordinal)
            .ThenBy(item => item.WarehouseCode, StringComparer.Ordinal)
            .ToList();
    }

    public void Add(StockValuationOpening opening) =>
        dbContext.StockValuationOpenings.Add(opening);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);

    public async Task SaveUpdateAsync(
        StockValuationOpening opening,
        StockValuationOpeningDetails details,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(opening);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var locked = await LockAndReloadAsync(opening.Id, cancellationToken);
        if (locked.Status != StockDocumentStatus.Draft)
        {
            throw Conflict(
                InventoryErrorCodes.InvalidLifecycle,
                "Yalnızca taslak açılış değerlemesi değiştirilebilir.");
        }

        locked.Update(details, utcNow);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task SavePostAsync(
        StockValuationOpening opening,
        DateTime postedAtUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(opening);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await StockValuationLock.AcquireExclusiveAsync(dbContext.Database, cancellationToken);

        var locked = await LockAndReloadAsync(opening.Id, cancellationToken);
        if (locked.Status != StockDocumentStatus.Draft)
        {
            throw Conflict(
                InventoryErrorCodes.InvalidLifecycle,
                "Yalnızca taslak açılış değerlemesi post edilebilir.");
        }

        if (await dbContext.StockValuationOpenings.AsNoTracking()
                .AnyAsync(item => item.Status == StockDocumentStatus.Posted, cancellationToken))
        {
            throw Conflict(
                InventoryErrorCodes.ValuationAlreadyActivated,
                "Stok değerlemesi zaten başlatılmış.");
        }

        // Read under the exclusive lock, so nothing can post stock between the coverage decision
        // and the entries written from it.
        var onHand = (await OnHandPairsAsync(cancellationToken)).ToDictionary(
            pair => (pair.ProductId, pair.WarehouseId),
            pair => pair.OnHandQuantity);

        await LockMastersAsync(locked, onHand.Keys, cancellationToken);

        var valuations = BuildValuations(locked, onHand);
        var costEntries = locked.Lines
            .OrderBy(line => line.ProductId).ThenBy(line => line.WarehouseId)
            .Select(line => StockCostEntry.ForOpeningValuation(
                Guid.CreateVersion7(),
                locked.Id,
                line.ProductId,
                line.WarehouseId,
                valuations[line.Id].ValuedQuantity,
                valuations[line.Id].Value,
                postedAtUtc))
            .ToArray();

        locked.Post(valuations, postedAtUtc);
        dbContext.StockCostEntries.AddRange(costEntries);

        await CommitAsync(
            transaction,
            InventoryErrorCodes.ValuationAlreadyActivated,
            "Stok değerlemesi zaten başlatılmış.",
            cancellationToken);
    }

    public async Task SaveReversalAsync(
        StockValuationOpening opening,
        DateTime reversedAtUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(opening);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await StockValuationLock.AcquireExclusiveAsync(dbContext.Database, cancellationToken);

        var locked = await LockAndReloadAsync(opening.Id, cancellationToken);
        if (locked.Status != StockDocumentStatus.Posted)
        {
            throw Conflict(
                InventoryErrorCodes.InvalidLifecycle,
                "Yalnızca post edilmiş açılış değerlemesi ters çevrilebilir.");
        }

        // Once a valued movement exists, reversing would strand cost entries computed from a value
        // that no longer exists and could drive on-hand value negative. From that point a
        // mis-stated opening cost is corrected the way any posted error is: a new document.
        if (await dbContext.StockCostEntries.AsNoTracking()
                .AnyAsync(entry => entry.StockMovementId != null, cancellationToken))
        {
            throw Conflict(
                InventoryErrorCodes.ValuationInUse,
                "Değerleme kullanılmaya başlandığı için açılış değerlemesi ters çevrilemez.");
        }

        var originals = await dbContext.StockCostEntries.AsNoTracking()
            .Where(entry => entry.StockValuationOpeningId == locked.Id
                            && entry.Source == StockCostEntrySource.OpeningValuation)
            .OrderBy(entry => entry.ProductId).ThenBy(entry => entry.WarehouseId)
            .ToListAsync(cancellationToken);
        if (originals.Count == 0)
        {
            throw Conflict(
                InventoryErrorCodes.InvalidLifecycle,
                "Açılış değerlemesine bağlı maliyet kaydı bulunamadı.");
        }

        dbContext.StockCostEntries.AddRange(originals.Select(original =>
            StockCostEntry.CreateReversal(
                Guid.CreateVersion7(), original, stockMovement: null, reversedAtUtc)));
        locked.MarkReversed(reversedAtUtc);

        await CommitAsync(
            transaction,
            InventoryErrorCodes.InvalidLifecycle,
            "Bu açılış değerlemesi daha önce ters çevrilmiş.",
            cancellationToken);
    }

    /// <summary>
    /// Checks that the document covers exactly the pairs holding stock, and computes what each line
    /// actually values.
    /// </summary>
    /// <remarks>
    /// Pairs at zero on-hand are correctly left out: zero quantity means zero value, so they need
    /// no row. A listed pair that holds nothing is refused rather than ignored, because it would
    /// otherwise put value into a pair with no quantity and break invariant I3.
    /// </remarks>
    private static Dictionary<Guid, StockValuationOpeningLineValuation> BuildValuations(
        StockValuationOpening opening,
        IReadOnlyDictionary<(Guid ProductId, Guid WarehouseId), decimal> onHand)
    {
        var covered = opening.Lines
            .Select(line => (line.ProductId, line.WarehouseId))
            .ToHashSet();

        if (onHand.Keys.Any(pair => !covered.Contains(pair)))
        {
            throw Conflict(
                InventoryErrorCodes.ValuationCoverageIncomplete,
                "Açılış değerlemesi, stoğu olan tüm ürün/depo kombinasyonlarını kapsamalıdır.");
        }

        var valuations = new Dictionary<Guid, StockValuationOpeningLineValuation>();
        foreach (var line in opening.Lines)
        {
            if (!onHand.TryGetValue((line.ProductId, line.WarehouseId), out var quantity))
            {
                throw Conflict(
                    InventoryErrorCodes.ValuationCoverageInvalid,
                    "Açılış değerlemesi satırı stoğu olmayan bir ürün/depo kombinasyonuna ait.");
            }

            var value = StockCostEntry.RoundValue(quantity * line.OpeningUnitCost);
            if (value <= 0m)
            {
                // A pair holding stock worth nothing could never be issued afterwards, because
                // issuing at zero cost is refused. Reject rather than create it.
                throw Conflict(
                    InventoryErrorCodes.InsufficientCost,
                    "Yetersiz stok değeri. Bu ürün için maliyet bilgisi eksik.");
            }

            valuations[line.Id] = new StockValuationOpeningLineValuation(quantity, value);
        }

        return valuations;
    }

    /// <summary>
    /// Takes the document's row lock and returns the aggregate as it exists under that lock.
    /// </summary>
    /// <remarks>
    /// The pre-lock snapshot is detached and the aggregate re-read for the same reason the
    /// purchasing repositories do it: a concurrent draft update replaces line rows outright, and
    /// merging a reload into the existing navigation would keep lines that no longer exist.
    /// </remarks>
    private async Task<StockValuationOpening> LockAndReloadAsync(
        Guid openingId,
        CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "StockValuationOpenings" WHERE "Id" = {openingId} FOR UPDATE""",
            cancellationToken);

        foreach (var entry in dbContext.ChangeTracker.Entries<StockValuationOpeningLine>()
                     .Where(entry => entry.Entity.StockValuationOpeningId == openingId).ToList())
        {
            entry.State = EntityState.Detached;
        }

        foreach (var entry in dbContext.ChangeTracker.Entries<StockValuationOpening>()
                     .Where(entry => entry.Entity.Id == openingId).ToList())
        {
            entry.State = EntityState.Detached;
        }

        return await dbContext.StockValuationOpenings.Include(item => item.Lines)
            .FirstAsync(item => item.Id == openingId, cancellationToken);
    }

    /// <summary>
    /// Locks the masters the document touches in the ADR-011 product-then-unit-then-warehouse
    /// order, so archive and base-unit changes cannot race the cutover.
    /// </summary>
    private async Task LockMastersAsync(
        StockValuationOpening opening,
        IEnumerable<(Guid ProductId, Guid WarehouseId)> onHandPairs,
        CancellationToken cancellationToken)
    {
        var pairs = onHandPairs
            .Concat(opening.Lines.Select(line => (line.ProductId, line.WarehouseId)))
            .Distinct()
            .ToArray();

        foreach (var productId in pairs.Select(pair => pair.ProductId).Distinct().Order())
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""SELECT 1 FROM "Products" WHERE "Id" = {productId} FOR SHARE""",
                cancellationToken);
        }

        var unitIds = await dbContext.Products.AsNoTracking()
            .Where(product => pairs.Select(pair => pair.ProductId).Contains(product.Id))
            .Select(product => product.BaseUnitOfMeasureId)
            .Distinct()
            .ToListAsync(cancellationToken);
        foreach (var unitId in unitIds.Order())
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""SELECT 1 FROM "UnitsOfMeasure" WHERE "Id" = {unitId} FOR SHARE""",
                cancellationToken);
        }

        foreach (var warehouseId in pairs.Select(pair => pair.WarehouseId).Distinct().Order())
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""SELECT 1 FROM "Warehouses" WHERE "Id" = {warehouseId} FOR SHARE""",
                cancellationToken);
        }
    }

    /// <summary>
    /// Every pair holding a non-zero derived quantity right now.
    /// </summary>
    /// <remarks>
    /// The grouped projection stays anonymous and the rows are materialised before anything is
    /// built from them: EF Core cannot translate a filter applied to a named type projected out of
    /// a <c>GroupBy</c>.
    /// </remarks>
    private async Task<List<OnHandPair>> OnHandPairsAsync(CancellationToken cancellationToken)
    {
        var rows = await dbContext.StockMovements.AsNoTracking()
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
            })
            .Where(pair => pair.OnHandQuantity != 0m)
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new OnHandPair(
                row.ProductId, row.UnitOfMeasureId, row.WarehouseId, row.OnHandQuantity))
            .ToList();
    }

    private async Task CommitAsync(
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction,
        string duplicateCode,
        string duplicateMessage,
        CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
            })
        {
            throw Conflict(duplicateCode, duplicateMessage);
        }
    }

    private IQueryable<StockValuationOpeningResponse> ToResponses(
        IQueryable<StockValuationOpening> query) =>
        query.Select(opening => new StockValuationOpeningResponse(
            opening.Id,
            opening.DocumentNumber,
            opening.DocumentDate,
            opening.Currency,
            opening.Note,
            opening.Status,
            opening.Lines.Sum(line => line.Value ?? 0m),
            opening.CreatedAtUtc,
            opening.UpdatedAtUtc,
            opening.PostedAtUtc,
            opening.ReversedAtUtc,
            opening.Lines.OrderBy(line => line.Id)
                .Select(line => new StockValuationOpeningLineResponse(
                    line.Id,
                    line.ProductId,
                    dbContext.Products.Where(product => product.Id == line.ProductId)
                        .Select(product => product.Code).First(),
                    dbContext.Products.Where(product => product.Id == line.ProductId)
                        .Select(product => product.Name).First(),
                    dbContext.Products.Where(product => product.Id == line.ProductId)
                        .Select(product => product.BaseUnitOfMeasureId).First(),
                    dbContext.UnitsOfMeasure
                        .Where(unit => unit.Id == dbContext.Products
                            .Where(product => product.Id == line.ProductId)
                            .Select(product => product.BaseUnitOfMeasureId).First())
                        .Select(unit => unit.Code).First(),
                    dbContext.UnitsOfMeasure
                        .Where(unit => unit.Id == dbContext.Products
                            .Where(product => product.Id == line.ProductId)
                            .Select(product => product.BaseUnitOfMeasureId).First())
                        .Select(unit => unit.QuantityScale).First(),
                    line.WarehouseId,
                    dbContext.Warehouses.Where(warehouse => warehouse.Id == line.WarehouseId)
                        .Select(warehouse => warehouse.Code).First(),
                    dbContext.Warehouses.Where(warehouse => warehouse.Id == line.WarehouseId)
                        .Select(warehouse => warehouse.Name).First(),
                    line.OpeningUnitCost,
                    line.ValuedQuantity,
                    line.Value))
                .ToList()));

    private static InventoryOperationException Conflict(string code, string message) =>
        new(OperationErrorKind.Conflict, code, message);

    private sealed record OnHandPair(
        Guid ProductId,
        Guid UnitOfMeasureId,
        Guid WarehouseId,
        decimal OnHandQuantity);
}
