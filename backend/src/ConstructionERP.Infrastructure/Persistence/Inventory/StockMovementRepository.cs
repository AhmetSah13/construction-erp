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

    /// <summary>
    /// On-hand quantity alongside the value backing it, per product and warehouse.
    /// </summary>
    /// <remarks>
    /// Quantity is ordered by <c>PostedAtUtc</c> and value by <c>ValuedAtUtc</c>, exactly as each
    /// ledger defines its own as-of position. Neither figure is stored.
    /// </remarks>
    public async Task<IReadOnlyList<StockValueResponse>> GetValueAsync(
        StockValueCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        // Every pair that has value also has movements, because value only ever accompanies a
        // movement or the opening valuation of quantity that movements produced. Reusing the
        // quantity summary therefore covers every pair and brings the master-data names with it.
        var onHand = await GetOnHandAsync(
            new StockSummaryCriteria(
                criteria.ProductId, criteria.WarehouseId, criteria.AsOfUtc, IncludeZero: true),
            cancellationToken);

        var entries = dbContext.StockCostEntries.AsNoTracking();
        if (criteria.ProductId is { } productId)
        {
            entries = entries.Where(entry => entry.ProductId == productId);
        }

        if (criteria.WarehouseId is { } warehouseId)
        {
            entries = entries.Where(entry => entry.WarehouseId == warehouseId);
        }

        if (criteria.AsOfUtc is { } asOfUtc)
        {
            entries = entries.Where(entry => entry.ValuedAtUtc <= asOfUtc);
        }

        var values = await entries
            .GroupBy(entry => new { entry.ProductId, entry.WarehouseId })
            .Select(group => new
            {
                group.Key.ProductId,
                group.Key.WarehouseId,
                OnHandValue = group.Sum(entry => entry.SignedCostValue),
            })
            .ToDictionaryAsync(
                value => (value.ProductId, value.WarehouseId),
                value => value.OnHandValue,
                cancellationToken);

        return onHand
            .Select(item =>
            {
                var value = values.GetValueOrDefault((item.ProductId, item.WarehouseId));
                return new StockValueResponse(
                    item.ProductId,
                    item.ProductCode,
                    item.ProductName,
                    item.UnitOfMeasureId,
                    item.UnitOfMeasureCode,
                    item.QuantityScale,
                    item.WarehouseId,
                    item.WarehouseCode,
                    item.WarehouseName,
                    item.OnHandQuantity,
                    value,
                    StockCostEntry.SupportedCurrency,
                    item.OnHandQuantity == 0m
                        ? null
                        : decimal.Round(
                            value / item.OnHandQuantity,
                            GoodsReceipt.UnitPriceScale,
                            MidpointRounding.AwayFromZero));
            })
            .Where(item => criteria.IncludeZero
                           || item.OnHandQuantity != 0m
                           || item.OnHandValue != 0m)
            .ToList();
    }

    public Task<StockMovement?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        dbContext.StockMovements.AsNoTracking()
            .FirstOrDefaultAsync(movement => movement.Id == id, cancellationToken);

    public async Task<IReadOnlyList<StockCostEntry>> PostAsync(
        IReadOnlyCollection<StockMovement> movements,
        IReadOnlyDictionary<Guid, StockCostIntent>? costIntents = null,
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

        // Step 0 of the ADR-011 INV-06 lock order, and the first lock this transaction takes when
        // it owns one. Callers that own their transaction take it themselves before their document
        // row lock; taking it again here is free, because advisory locks are counted.
        await StockValuationLock.AcquireSharedAsync(dbContext.Database, cancellationToken);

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

        var onHandByPair = new Dictionary<(Guid ProductId, Guid WarehouseId), decimal>();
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

            onHandByPair[pair] = current;
        }

        var costEntries = await BuildCostEntriesAsync(
            movements, costIntents, onHandByPair, cancellationToken);

        dbContext.StockMovements.AddRange(movements);
        dbContext.StockCostEntries.AddRange(costEntries);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return costEntries;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException postgres)
        {
            if (postgres.ConstraintName == "UX_StockMovements_Source")
            {
                throw Conflict(
                    InventoryErrorCodes.DuplicateSource,
                    "Bu kaynak için stok hareketi zaten oluşturulmuş.");
            }

            if (postgres.ConstraintName == "UX_StockMovements_ReversalOfStockMovementId"
                || postgres.ConstraintName == "UX_StockCostEntries_ReversalOfStockCostEntryId")
            {
                throw Conflict(
                    InventoryErrorCodes.InvalidLifecycle,
                    "Bu stok hareketi daha önce ters çevrilmiş.");
            }

            if (postgres.ConstraintName == "UX_StockCostEntries_StockMovementId")
            {
                throw Conflict(
                    InventoryErrorCodes.DuplicateSource,
                    "Bu stok hareketi için maliyet kaydı zaten oluşturulmuş.");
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

    /// <summary>
    /// Decides what each movement in this batch is worth, under the locks the caller already holds.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Returns nothing at all while the system is unvalued: pre-cutover movements carry no cost,
    /// permanently and correctly (invariant I4b). Once a valuation opening is active, every
    /// movement in the batch gets exactly one entry or the whole post is refused.
    /// </para>
    /// <para>
    /// Pairs are walked in the same order their advisory locks were taken, and each pair's running
    /// quantity and value carry across the movements of one document, so a later line sees what its
    /// predecessors consumed.
    /// </para>
    /// </remarks>
    private async Task<List<StockCostEntry>> BuildCostEntriesAsync(
        IReadOnlyCollection<StockMovement> movements,
        IReadOnlyDictionary<Guid, StockCostIntent>? costIntents,
        IReadOnlyDictionary<(Guid ProductId, Guid WarehouseId), decimal> onHandByPair,
        CancellationToken cancellationToken)
    {
        var cutoverAtUtc = await ActiveCutoverAsync(cancellationToken);
        if (cutoverAtUtc is null)
        {
            return [];
        }

        // The boundary race: this batch chose its posting timestamp before it queued for the shared
        // valuation lock, and the cutover committed while it waited. Writing it now would leave a
        // movement stamped before the cutover carrying a cost entry, which is exactly what I4b
        // forbids. Refusing is safe and retrying succeeds, because the next attempt stamps itself
        // after the cutover.
        if (movements.Any(movement => movement.PostedAtUtc < cutoverAtUtc.Value))
        {
            throw Conflict(
                InventoryErrorCodes.ConcurrentConflict,
                "Stok, eşzamanlı bir işlem nedeniyle değişti. Lütfen tekrar deneyin.");
        }

        var originalEntries = await LoadReversedCostEntriesAsync(movements, cancellationToken);
        var valueByPair = new Dictionary<(Guid, Guid), decimal>();
        foreach (var pair in onHandByPair.Keys)
        {
            valueByPair[pair] = await dbContext.StockCostEntries.AsNoTracking()
                .Where(entry => entry.ProductId == pair.ProductId
                                && entry.WarehouseId == pair.WarehouseId)
                .SumAsync(entry => (decimal?)entry.SignedCostValue, cancellationToken) ?? 0m;
        }

        var quantityByPair = onHandByPair.ToDictionary(item => item.Key, item => item.Value);
        var entries = new List<StockCostEntry>(movements.Count);

        foreach (var movement in movements
                     .OrderBy(movement => movement.ProductId)
                     .ThenBy(movement => movement.WarehouseId)
                     .ThenBy(movement => movement.Id))
        {
            var pair = (movement.ProductId, movement.WarehouseId);
            var quantity = quantityByPair[pair];
            var value = valueByPair[pair];

            if (movement.IsReversal
                && originalEntries.TryGetValue(movement.ReversalOfStockMovementId!.Value, out var original))
            {
                // The persisted amount, never a recomputed one: a purchase posted in between must
                // not be able to change what a correction gives back.
                EnsureReversalLeavesTheLedgerConsistent(movement, original, quantity, value);
                entries.Add(StockCostEntry.CreateReversal(
                    Guid.CreateVersion7(), original, movement, movement.PostedAtUtc));
                valueByPair[pair] = value - original.SignedCostValue;
                quantityByPair[pair] = quantity + movement.SignedQuantity;
                continue;
            }

            var intent = ResolveIntent(movement, costIntents);
            var magnitude = movement.SignedQuantity > 0m
                ? InboundValue(movement, intent)
                : OutboundValue(movement, intent, quantity, value);

            entries.Add(StockCostEntry.ForMovement(
                Guid.CreateVersion7(), movement, magnitude, SourceOf(movement)));
            valueByPair[pair] = movement.SignedQuantity > 0m ? value + magnitude : value - magnitude;
            quantityByPair[pair] = quantity + movement.SignedQuantity;
        }

        return entries;
    }

    /// <summary>
    /// Refuses a reversal whose exact counter-entry would leave the pair's value inconsistent.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A reversal gives back exactly what its original entry took, and that amount is never
    /// adjusted — adjusting it is how a later purchase would quietly rewrite an earlier
    /// correction. But between the two, other outbound lines may have consumed value at an average
    /// blended from cheaper or dearer stock, so giving the persisted amount back can leave on-hand
    /// value negative (breaking I2) or non-zero at zero quantity (breaking I3).
    /// </para>
    /// <para>
    /// Where the exact amount no longer fits, the reversal is refused rather than silently
    /// reshaped. The operator's remedy is the one ADR-011 prescribes for every correction after
    /// value has moved on: a new ordinary document, which states its own cost.
    /// </para>
    /// </remarks>
    private static void EnsureReversalLeavesTheLedgerConsistent(
        StockMovement movement,
        StockCostEntry original,
        decimal quantityBefore,
        decimal valueBefore)
    {
        var valueAfter = valueBefore - original.SignedCostValue;
        var quantityAfter = quantityBefore + movement.SignedQuantity;

        if (valueAfter < 0m || (quantityAfter == 0m && valueAfter != 0m))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.InsufficientCost,
                "Bu belgenin stok değeri sonradan tüketildiği için ters çevrilemez. "
                + "Düzeltme için yeni bir stok belgesi oluşturun.");
        }
    }

    /// <summary>
    /// What a movement with no supplied intent means.
    /// </summary>
    /// <remarks>
    /// An outbound consumes the pair's moving average, which needs no caller input. An inbound has
    /// no cost the ledger can derive without inventing one, so it is refused rather than valued at
    /// zero — this is the post-time half of the <c>UnitCost</c> requirement on inbound adjustment
    /// lines. A reversal whose original carries no cost entry reverses a pre-cutover movement; the
    /// outbound direction can still consume the average the operator's opening established, but the
    /// inbound direction would have to invent a cost and is refused.
    /// </remarks>
    private static StockCostIntent ResolveIntent(
        StockMovement movement,
        IReadOnlyDictionary<Guid, StockCostIntent>? costIntents)
    {
        if (costIntents is not null
            && !movement.IsReversal
            && costIntents.TryGetValue(movement.Id, out var intent))
        {
            return intent;
        }

        if (movement.SignedQuantity > 0m)
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.MissingUnitCost,
                "Bu satır için birim maliyet zorunludur.");
        }

        return StockCostIntent.MovingAverage;
    }

    private static decimal InboundValue(StockMovement movement, StockCostIntent intent)
    {
        if (intent.Basis != StockCostBasis.Explicit || intent.Value is not { } requested)
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.MissingUnitCost,
                "Bu satır için birim maliyet zorunludur.");
        }

        var value = StockCostEntry.RoundValue(requested);

        // Quantity must never enter a pair without value: a pair holding stock worth nothing could
        // never be issued afterwards, and invariant I3 would no longer hold in either direction.
        if (value <= 0m)
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.InsufficientCost,
                "Yetersiz stok değeri. Bu ürün için maliyet bilgisi eksik.");
        }

        _ = movement;
        return value;
    }

    /// <summary>
    /// What an outbound movement takes out of the pair, applying the ADR-011 INV-06 residual rule.
    /// </summary>
    /// <remarks>
    /// The line that empties the pair takes the whole remaining value, which is what makes value
    /// reach exactly zero whenever quantity does. Every other line takes what it asks for, capped
    /// at what is there, so on-hand value can never go negative. The average is used unrounded;
    /// only the product of quantity and average is rounded.
    /// </remarks>
    private static decimal OutboundValue(
        StockMovement movement,
        StockCostIntent intent,
        decimal quantityBefore,
        decimal valueBefore)
    {
        if (valueBefore <= 0m)
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.InsufficientCost,
                "Yetersiz stok değeri. Bu ürün için maliyet bilgisi eksik.");
        }

        if (quantityBefore + movement.SignedQuantity == 0m)
        {
            return valueBefore;
        }

        var requested = intent.Basis == StockCostBasis.Explicit && intent.Value is { } value
            ? StockCostEntry.RoundValue(value)
            : StockCostEntry.RoundValue(
                -movement.SignedQuantity * (valueBefore / quantityBefore));

        return Math.Min(requested, valueBefore);
    }

    /// <summary>
    /// The cost entries of the movements this batch reverses, keyed by the movement they value.
    /// </summary>
    /// <remarks>
    /// A missing key means the reversed movement posted before the cutover and therefore has no
    /// cost — an ordinary, permanent state, not a gap.
    /// </remarks>
    private async Task<Dictionary<Guid, StockCostEntry>> LoadReversedCostEntriesAsync(
        IReadOnlyCollection<StockMovement> movements,
        CancellationToken cancellationToken)
    {
        var originalIds = movements
            .Where(movement => movement.IsReversal)
            .Select(movement => movement.ReversalOfStockMovementId!.Value)
            .ToArray();

        if (originalIds.Length == 0)
        {
            return [];
        }

        return await dbContext.StockCostEntries.AsNoTracking()
            .Where(entry => entry.StockMovementId != null
                            && originalIds.Contains(entry.StockMovementId.Value))
            .ToDictionaryAsync(entry => entry.StockMovementId!.Value, cancellationToken);
    }

    /// <summary>The <c>PostedAtUtc</c> of the active Posted valuation opening, if there is one.</summary>
    private async Task<DateTime?> ActiveCutoverAsync(CancellationToken cancellationToken) =>
        await dbContext.StockValuationOpenings.AsNoTracking()
            .Where(opening => opening.Status == StockDocumentStatus.Posted)
            .Select(opening => opening.PostedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    private static StockCostEntrySource SourceOf(StockMovement movement) => movement.SourceType switch
    {
        StockMovementSourceType.OpeningStock => StockCostEntrySource.OpeningStock,
        StockMovementSourceType.Adjustment => StockCostEntrySource.Adjustment,
        StockMovementSourceType.PurchaseReceipt => StockCostEntrySource.GoodsReceipt,
        StockMovementSourceType.SupplierReturn => StockCostEntrySource.SupplierReturn,
        StockMovementSourceType.ProjectIssue => StockCostEntrySource.ProjectIssue,
        StockMovementSourceType.ProjectReturn => StockCostEntrySource.ProjectReturn,
        StockMovementSourceType.MaterialSale => StockCostEntrySource.MaterialSale,
        StockMovementSourceType.CustomerReturn => StockCostEntrySource.CustomerReturn,
        _ => throw new InventoryOperationException(
            OperationErrorKind.Conflict,
            InventoryErrorCodes.InvalidLifecycle,
            "Bu belge türü için stok değerleme henüz tanımlı değil."),
    };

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
