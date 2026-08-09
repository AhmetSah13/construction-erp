using ConstructionERP.Application.Common;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace ConstructionERP.Infrastructure.Persistence.Inventory;

/// <summary>
/// EF Core persistence for supplier returns.
/// </summary>
/// <remarks>
/// <para>
/// Posting takes locks in one fixed order: the return row, then its source goods receipt, then
/// the referenced receipt lines by ascending identifier, then the receipt-owned expense, and
/// finally the ADR-011 stock master and (product, warehouse) advisory locks taken by
/// <see cref="IStockMovementRepository.PostAsync"/>. Goods-receipt posting and reversal take the
/// receipt and expense locks in that same relative order, so the paths serialize rather than
/// deadlock.
/// </para>
/// <para>
/// Two database constraints are the final barrier behind the lifecycle checks:
/// <c>UX_StockMovements_Source</c> (and its reversal counterpart) for the quantity ledger, and
/// <c>IX_FinancialMovements_SupplierReturnId_Kind</c> for the payable credit. A duplicate or
/// concurrent post/reversal therefore fails with a stable conflict instead of doubling an effect.
/// </para>
/// <para>
/// A posted return writes two amounts that are deliberately independent. The payable credit is
/// the commercial figure inherited from the source receipt line under the INV-05C residual rules.
/// The <c>StockCostEntry</c> is the inventory figure: the material leaves the warehouse at the
/// pair's current moving weighted average, exactly like any other outbound. Purchase price and
/// carrying cost diverge as soon as other movements blend the average, and neither figure is
/// derived from the other (ADR-011 INV-06 section 9.1).
/// </para>
/// </remarks>
internal sealed class SupplierReturnRepository(
    ConstructionErpDbContext dbContext,
    IStockMovementRepository stockMovements) : ISupplierReturnRepository
{
    public async Task<PagedResult<SupplierReturnResponse>> SearchAsync(
        SupplierReturnSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = Filter(dbContext.SupplierReturns.AsNoTracking(), criteria);
        var totalCount = await query.CountAsync(cancellationToken);
        var items = await ToResponses(query
                .OrderByDescending(item => item.ReturnDate)
                .ThenByDescending(item => item.CreatedAtUtc))
            .Skip(criteria.Pagination.Skip)
            .Take(criteria.Pagination.PageSize)
            .ToListAsync(cancellationToken);
        return new(items, criteria.Pagination.Page, criteria.Pagination.PageSize, totalCount);
    }

    public Task<SupplierReturnResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        ToResponses(dbContext.SupplierReturns.AsNoTracking().Where(item => item.Id == id))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<SupplierReturn?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        dbContext.SupplierReturns
            .Include(supplierReturn => supplierReturn.Lines)
            .FirstOrDefaultAsync(supplierReturn => supplierReturn.Id == id, cancellationToken);

    public Task<bool> ReturnNumberExistsAsync(
        string returnNumber,
        CancellationToken cancellationToken = default) =>
        dbContext.SupplierReturns.AnyAsync(
            supplierReturn => supplierReturn.ReturnNumber == returnNumber,
            cancellationToken);

    public async Task<decimal> SumPostedQuantityForReceiptLineAsync(
        Guid goodsReceiptLineId,
        Guid? excludingReturnId = null,
        CancellationToken cancellationToken = default) =>
        await PostedReturnLines(excludingReturnId)
            .Where(line => line.GoodsReceiptLineId == goodsReceiptLineId)
            .SumAsync(line => line.Quantity, cancellationToken);

    public Task<bool> HasOpenDraftForSupplierAsync(
        Guid supplierPartyId,
        CancellationToken cancellationToken = default) =>
        dbContext.SupplierReturns.AsNoTracking().AnyAsync(
            supplierReturn => supplierReturn.Status == PurchasingDocumentStatus.Draft
                              && supplierReturn.SupplierPartyId == supplierPartyId,
            cancellationToken);

    public Task<bool> HasOpenDraftForProductAsync(
        Guid productId,
        CancellationToken cancellationToken = default) =>
        DraftLines().AnyAsync(line => line.ProductId == productId, cancellationToken);

    public Task<bool> HasOpenDraftForUnitOfMeasureAsync(
        Guid unitOfMeasureId,
        CancellationToken cancellationToken = default) =>
        DraftLines().AnyAsync(
            line => line.UnitOfMeasureId == unitOfMeasureId,
            cancellationToken);

    public Task<bool> HasOpenDraftForWarehouseAsync(
        Guid warehouseId,
        CancellationToken cancellationToken = default) =>
        dbContext.SupplierReturns.AsNoTracking().AnyAsync(
            supplierReturn => supplierReturn.Status == PurchasingDocumentStatus.Draft
                              && supplierReturn.WarehouseId == warehouseId,
            cancellationToken);

    public void Add(SupplierReturn supplierReturn) =>
        dbContext.SupplierReturns.Add(supplierReturn);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);

    public async Task SaveUpdateAsync(
        SupplierReturn supplierReturn,
        GoodsReceipt sourceReceipt,
        SupplierReturnDetails details,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(supplierReturn);

        // The parent return row is locked first, exactly as posting and reversal do, and before
        // the entity is mutated: the service's earlier status read was unlocked, so a post that
        // committed in between must be seen here rather than silently overwritten. No child or
        // source-receipt lock is taken — a draft edit writes only this document, and posting
        // revalidates the source receipt under its own lock.
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var locked = await LockAndReloadReturnAsync(supplierReturn.Id, cancellationToken);
        if (locked.Status != PurchasingDocumentStatus.Draft)
        {
            throw Conflict("Yalnızca taslak tedarikçi iadesi değiştirilebilir.");
        }

        locked.Update(sourceReceipt, details, utcNow);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task SavePostAsync(
        SupplierReturn supplierReturn,
        DateTime postedAtUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(supplierReturn);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await StockValuationLock.AcquireSharedAsync(dbContext.Database, cancellationToken);
        var locked = await LockAndReloadReturnAsync(supplierReturn.Id, cancellationToken);
        if (locked.Status != PurchasingDocumentStatus.Draft)
        {
            throw Conflict("Yalnızca taslak tedarikçi iadesi post edilebilir.");
        }

        var receipt = await LockReceiptAsync(locked, cancellationToken);
        if (receipt.Status != PurchasingDocumentStatus.Posted)
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.SourceReceiptNotPosted,
                "Tedarikçi iadesi yalnızca post edilmiş bir mal kabulüne yapılabilir.");
        }

        await LockReceiptLinesAsync(locked, cancellationToken);
        await EnsureRemainingReturnableAsync(locked, receipt, cancellationToken);

        var expense = await LockReceiptExpenseAsync(receipt, cancellationToken);

        // Decided under the receipt-line locks taken above, so concurrent returns against the
        // same line cannot both read the same uncredited residual.
        var allocations = await AllocateCreditsAsync(locked, receipt, cancellationToken);

        // Stock first, then the payable: a return that cannot leave the warehouse must not
        // credit the supplier, and the whole transaction rolls back either way.
        var outbound = await BuildOutboundMovementsAsync(
            locked, receipt, postedAtUtc, cancellationToken);

        // A supplier return is an ordinary outbound warehouse movement, so it consumes stock value
        // at the pair's current moving weighted average — exactly like a negative adjustment or a
        // project issue, and deliberately not at the price its source receipt line charged.
        //
        // The two figures answer different questions. The payable credit below is a commercial
        // fact: what this supplier is owed back, inherited from the receipt under the INV-05C
        // residual rules. The cost entry is an inventory fact: what the material leaving the
        // warehouse is carried at right now. Once other movements have blended the pair's average,
        // those two legitimately differ, and forcing them to agree would have to either fabricate
        // an inventory cost or distort the payable.
        await stockMovements.PostAsync(
            outbound,
            outbound.ToDictionary(
                movement => movement.Id,
                _ => StockCostIntent.MovingAverage),
            cancellationToken);

        var total = allocations.Values.Sum();
        await EnsureOutstandingLiabilityAsync(expense, total, cancellationToken);

        dbContext.FinancialMovements.Add(FinancialMovement.ForSupplierReturnCredit(
            locked.Id,
            locked.ReturnNumber,
            expense,
            total,
            locked.ReturnDate,
            postedAtUtc));
        locked.Post(allocations, postedAtUtc);

        await CommitAsync(
            transaction, "Bu tedarikçi iadesi daha önce post edilmiş.", cancellationToken);
    }

    public async Task SaveReversalAsync(
        SupplierReturn supplierReturn,
        DateTime reversedAtUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(supplierReturn);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await StockValuationLock.AcquireSharedAsync(dbContext.Database, cancellationToken);
        var locked = await LockAndReloadReturnAsync(supplierReturn.Id, cancellationToken);
        if (locked.Status != PurchasingDocumentStatus.Posted)
        {
            throw Conflict(
                "Bu tedarikçi iadesi daha önce ters çevrilmiş veya henüz post edilmemiş.");
        }

        var receipt = await LockReceiptAsync(locked, cancellationToken);
        var expense = await LockReceiptExpenseAsync(receipt, cancellationToken);

        if (!locked.IsFullyCredited)
        {
            throw Conflict("Tedarikçi iadesinin post edilmiş alacak tutarı bulunamadı.");
        }

        var originals = await dbContext.StockMovements.AsNoTracking()
            .Where(movement => movement.SourceType == StockMovementSourceType.SupplierReturn
                               && movement.SourceDocumentId == locked.Id
                               && movement.ReversalOfStockMovementId == null)
            .OrderBy(movement => movement.SourceLineId)
            .ToListAsync(cancellationToken);
        if (originals.Count == 0)
        {
            throw Conflict("Tedarikçi iadesine bağlı stok hareketi bulunamadı.");
        }

        var reversals = originals.Select(original => StockMovement.CreateReversal(
            Guid.CreateVersion7(),
            original,
            StockMovementSourceType.SupplierReturn,
            locked.Id,
            original.Id,
            StockMovementSourceLeg.Primary,
            locked.ReturnDate,
            reversedAtUtc)).ToArray();

        // No intents: the counter cost entries put back exactly the value each original entry
        // took out, read from the persisted rows. Recomputing at today's average would give the
        // warehouse back a different amount than the return removed, and later purchases would
        // silently change what an old correction is worth.
        await stockMovements.PostAsync(reversals, cancellationToken: cancellationToken);

        // The amount actually posted, read back from the lines — never recomputed from quantity
        // and price, which would drop the residual cent the allocation assigned. This is the
        // commercial credit, and it is decided independently of the stock value above.
        dbContext.FinancialMovements.Add(FinancialMovement.ForReversedSupplierReturnCredit(
            locked.Id,
            locked.ReturnNumber,
            expense,
            locked.CreditedTotal,
            locked.ReturnDate,
            reversedAtUtc));
        locked.MarkReversed(reversedAtUtc);

        await CommitAsync(
            transaction, "Bu tedarikçi iadesi daha önce ters çevrilmiş.", cancellationToken);
    }

    /// <summary>
    /// Takes the return's row lock and returns the aggregate as it exists under that lock.
    /// </summary>
    /// <remarks>
    /// Everything the caller read before the lock is a guess. Reloading the tracked graph in
    /// place is not enough: a concurrent draft update replaces line rows outright, and
    /// <c>Collection(...).Load()</c> merges query results into the existing navigation without
    /// evicting lines that have since been deleted. The pre-lock snapshot is therefore detached
    /// and the aggregate re-read, so posting and reversal always act on the committed lines.
    /// </remarks>
    private async Task<SupplierReturn> LockAndReloadReturnAsync(
        Guid supplierReturnId,
        CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "SupplierReturns" WHERE "Id" = {supplierReturnId} FOR UPDATE""",
            cancellationToken);

        foreach (var entry in dbContext.ChangeTracker.Entries<SupplierReturnLine>()
                     .Where(entry => entry.Entity.SupplierReturnId == supplierReturnId).ToList())
        {
            entry.State = EntityState.Detached;
        }

        foreach (var entry in dbContext.ChangeTracker.Entries<SupplierReturn>()
                     .Where(entry => entry.Entity.Id == supplierReturnId).ToList())
        {
            entry.State = EntityState.Detached;
        }

        return await dbContext.SupplierReturns.Include(item => item.Lines)
            .FirstAsync(item => item.Id == supplierReturnId, cancellationToken);
    }

    private async Task<GoodsReceipt> LockReceiptAsync(
        SupplierReturn supplierReturn,
        CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "GoodsReceipts" WHERE "Id" = {supplierReturn.GoodsReceiptId} FOR UPDATE""",
            cancellationToken);
        var receipt = await dbContext.GoodsReceipts.Include(item => item.Lines)
            .FirstOrDefaultAsync(item => item.Id == supplierReturn.GoodsReceiptId, cancellationToken)
            ?? throw Conflict("Tedarikçi iadesinin kaynak mal kabulü bulunamadı.");
        await dbContext.Entry(receipt).ReloadAsync(cancellationToken);
        await dbContext.Entry(receipt).Collection(item => item.Lines).LoadAsync(cancellationToken);
        return receipt;
    }

    /// <summary>
    /// Locks the referenced receipt lines by ascending identifier, so concurrent partial returns
    /// against the same line serialize on a stable order and neither can read a stale remainder.
    /// </summary>
    private async Task LockReceiptLinesAsync(
        SupplierReturn supplierReturn,
        CancellationToken cancellationToken)
    {
        foreach (var lineId in supplierReturn.Lines
                     .Select(line => line.GoodsReceiptLineId).Distinct().Order())
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""SELECT 1 FROM "GoodsReceiptLines" WHERE "Id" = {lineId} FOR UPDATE""",
                cancellationToken);
        }
    }

    private async Task EnsureRemainingReturnableAsync(
        SupplierReturn supplierReturn,
        GoodsReceipt receipt,
        CancellationToken cancellationToken)
    {
        var receiptLines = receipt.Lines.ToDictionary(line => line.Id);

        foreach (var line in supplierReturn.Lines.OrderBy(line => line.GoodsReceiptLineId))
        {
            if (!receiptLines.TryGetValue(line.GoodsReceiptLineId, out var receiptLine))
            {
                throw Conflict("İade satırı kaynak mal kabulünün bir satırına ait değil.");
            }

            var alreadyReturned = await PostedReturnLines(supplierReturn.Id)
                .Where(posted => posted.GoodsReceiptLineId == line.GoodsReceiptLineId)
                .SumAsync(posted => posted.Quantity, cancellationToken);
            var remaining = receiptLine.Quantity - alreadyReturned;

            if (line.Quantity > remaining)
            {
                throw new InventoryOperationException(
                    OperationErrorKind.Conflict,
                    InventoryErrorCodes.ReturnQuantityExceeded,
                    $"İade miktarı kalan iade edilebilir miktarı aşıyor. Kalan miktar: {remaining}.");
            }
        }
    }

    /// <summary>
    /// Decides what payable credit each return line receives, independently per source receipt
    /// line, so partial returns can never over- or under-credit that line's rounded total.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The receipt line's liability was rounded once, from received quantity times unit price.
    /// Rounding each partial return on its own would not add back up to it, so each line takes
    /// its own rounded amount capped at what is still uncredited, and the return that completes
    /// the received quantity takes the whole remaining residual — a cent more or a cent less
    /// than its own rounding, whichever settles the line exactly.
    /// </para>
    /// <para>
    /// The cap also means a legitimate final return is never rejected merely because earlier
    /// partial rounding consumed an extra cent; it is credited what is actually left.
    /// </para>
    /// </remarks>
    private async Task<Dictionary<Guid, decimal>> AllocateCreditsAsync(
        SupplierReturn supplierReturn,
        GoodsReceipt receipt,
        CancellationToken cancellationToken)
    {
        var receiptLines = receipt.Lines.ToDictionary(line => line.Id);
        var allocations = new Dictionary<Guid, decimal>();

        // One return document cannot reference the same receipt line twice, so each iteration
        // reads a residual no other line of this document has touched.
        foreach (var line in supplierReturn.Lines.OrderBy(line => line.GoodsReceiptLineId))
        {
            if (!receiptLines.TryGetValue(line.GoodsReceiptLineId, out var receiptLine))
            {
                throw Conflict("İade satırı kaynak mal kabulünün bir satırına ait değil.");
            }

            var postedLines = PostedReturnLines(supplierReturn.Id)
                .Where(posted => posted.GoodsReceiptLineId == line.GoodsReceiptLineId);
            var creditedSoFar = await postedLines
                .SumAsync(posted => (decimal?)posted.CreditedAmount, cancellationToken) ?? 0m;
            var returnedSoFar = await postedLines
                .SumAsync(posted => (decimal?)posted.Quantity, cancellationToken) ?? 0m;

            var receiptLineTotal = decimal.Round(
                receiptLine.Quantity * receiptLine.UnitPrice, 2, MidpointRounding.AwayFromZero);
            var uncredited = Math.Max(receiptLineTotal - creditedSoFar, 0m);

            allocations[line.Id] = returnedSoFar + line.Quantity == receiptLine.Quantity
                ? uncredited
                : Math.Min(line.IndicativeLineTotal, uncredited);
        }

        return allocations;
    }

    private async Task<Expense> LockReceiptExpenseAsync(
        GoodsReceipt receipt,
        CancellationToken cancellationToken)
    {
        if (receipt.ExpenseId is not { } expenseId)
        {
            throw Conflict("Mal kabulüne bağlı gider bulunamadı.");
        }

        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "Expenses" WHERE "Id" = {expenseId} FOR UPDATE""",
            cancellationToken);
        var expense = await dbContext.Expenses.FirstAsync(
            item => item.Id == expenseId, cancellationToken);
        await dbContext.Entry(expense).ReloadAsync(cancellationToken);

        if (expense.Status != ExpenseStatus.Posted
            || expense.SourceType != ExpenseSourceType.PurchaseReceipt
            || expense.SourceDocumentId != receipt.Id)
        {
            throw Conflict("Mal kabulüne bağlı gider geçerli durumda değil.");
        }

        return expense;
    }

    /// <summary>
    /// The receipt liability still outstanding, derived from the append-only payable movements
    /// for the expense — the original liability, its supplier payments and earlier return
    /// credits. A return may never push it below zero.
    /// </summary>
    private async Task EnsureOutstandingLiabilityAsync(
        Expense expense,
        decimal creditAmount,
        CancellationToken cancellationToken)
    {
        var outstanding = await dbContext.FinancialMovements.AsNoTracking()
            .Where(movement => movement.ExpenseId == expense.Id)
            .SumAsync(movement => movement.SignedAmount, cancellationToken);

        if (creditAmount > outstanding)
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.InsufficientPayable,
                "Mal kabulünün kalan borcu iade tutarından az. "
                + $"Kalan borç: {outstanding} {expense.Currency}.");
        }
    }

    private async Task<IReadOnlyCollection<StockMovement>> BuildOutboundMovementsAsync(
        SupplierReturn supplierReturn,
        GoodsReceipt receipt,
        DateTime postedAtUtc,
        CancellationToken cancellationToken)
    {
        var productIds = supplierReturn.Lines.Select(line => line.ProductId).Distinct().Order().ToArray();
        var products = await dbContext.Products.Where(product => productIds.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, cancellationToken);
        var unitIds = supplierReturn.Lines.Select(line => line.UnitOfMeasureId).Distinct().Order().ToArray();
        var units = await dbContext.UnitsOfMeasure.Where(unit => unitIds.Contains(unit.Id))
            .ToDictionaryAsync(unit => unit.Id, cancellationToken);
        var warehouse = await dbContext.Warehouses.FirstOrDefaultAsync(
            item => item.Id == receipt.WarehouseId, cancellationToken);
        if (warehouse is null)
        {
            throw new InventoryOperationException(OperationErrorKind.Validation,
                InventoryErrorCodes.ArchivedWarehouse, "Seçilen depo bulunamadı.");
        }

        return supplierReturn.Lines
            .OrderBy(line => line.ProductId).ThenBy(line => line.Id)
            .Select(line =>
            {
                if (!products.TryGetValue(line.ProductId, out var product)
                    || !units.TryGetValue(line.UnitOfMeasureId, out var unit))
                {
                    throw new InventoryOperationException(OperationErrorKind.Validation,
                        InventoryErrorCodes.ArchivedProduct,
                        "İade satırındaki ürün veya ölçü birimi bulunamadı.");
                }

                return StockMovement.Create(
                    Guid.CreateVersion7(), product, unit, warehouse, line.Quantity,
                    StockMovementDirection.Out, StockMovementKind.SupplierReturn,
                    StockMovementSourceType.SupplierReturn, supplierReturn.Id, line.Id,
                    StockMovementSourceLeg.Primary, supplierReturn.ReturnDate, postedAtUtc);
            })
            .ToArray();
    }

    private async Task CommitAsync(
        IDbContextTransaction transaction,
        string duplicateMessage,
        CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            throw Conflict(duplicateMessage);
        }
    }

    private IQueryable<SupplierReturnLine> PostedReturnLines(Guid? excludingReturnId) =>
        dbContext.SupplierReturns.AsNoTracking()
            .Where(supplierReturn => supplierReturn.Status == PurchasingDocumentStatus.Posted
                                     && (excludingReturnId == null
                                         || supplierReturn.Id != excludingReturnId))
            .SelectMany(supplierReturn => supplierReturn.Lines);

    private IQueryable<SupplierReturnLine> DraftLines() =>
        dbContext.SupplierReturns.AsNoTracking()
            .Where(supplierReturn => supplierReturn.Status == PurchasingDocumentStatus.Draft)
            .SelectMany(supplierReturn => supplierReturn.Lines);

    private static IQueryable<SupplierReturn> Filter(
        IQueryable<SupplierReturn> query,
        SupplierReturnSearchCriteria criteria)
    {
        if (criteria.Status is { } status) query = query.Where(item => item.Status == status);
        if (criteria.GoodsReceiptId is { } receipt) query = query.Where(item => item.GoodsReceiptId == receipt);
        if (criteria.SupplierPartyId is { } supplier) query = query.Where(item => item.SupplierPartyId == supplier);
        if (criteria.WarehouseId is { } warehouse) query = query.Where(item => item.WarehouseId == warehouse);
        if (criteria.FromDate is { } from) query = query.Where(item => item.ReturnDate >= from);
        if (criteria.ToDate is { } to) query = query.Where(item => item.ReturnDate <= to);
        return query;
    }

    // Split query for the same reason as GoodsReceiptRepository.ToResponses: the correlated
    // PostedReturnQuantity Sum() inside the Lines projection cannot be inlined alongside the
    // other per-line scalar subqueries without Npgsql raising NpgsqlOperationInProgressException
    // on the still-open outer reader.
    private IQueryable<SupplierReturnResponse> ToResponses(IQueryable<SupplierReturn> query) =>
        query.AsSplitQuery().Select(supplierReturn => new SupplierReturnResponse(
            supplierReturn.Id, supplierReturn.ReturnNumber, supplierReturn.GoodsReceiptId,
            dbContext.GoodsReceipts.Where(receipt => receipt.Id == supplierReturn.GoodsReceiptId)
                .Select(receipt => receipt.ReceiptNumber).First(),
            supplierReturn.SupplierPartyId,
            dbContext.Parties.Where(party => party.Id == supplierReturn.SupplierPartyId)
                .Select(party => party.DisplayName).First(),
            supplierReturn.WarehouseId,
            dbContext.Warehouses.Where(warehouse => warehouse.Id == supplierReturn.WarehouseId)
                .Select(warehouse => warehouse.Code).First(),
            dbContext.Warehouses.Where(warehouse => warehouse.Id == supplierReturn.WarehouseId)
                .Select(warehouse => warehouse.Name).First(),
            supplierReturn.ReturnDate, supplierReturn.Currency, supplierReturn.ExternalReference,
            supplierReturn.Note, supplierReturn.Status,
            // Credited money once posted, indicative rounding while still a draft.
            supplierReturn.Lines.Sum(line =>
                line.CreditedAmount ?? Math.Round(line.Quantity * line.UnitPrice, 2)),
            supplierReturn.CreatedAtUtc, supplierReturn.UpdatedAtUtc,
            supplierReturn.PostedAtUtc, supplierReturn.ReversedAtUtc,
            supplierReturn.Lines.OrderBy(line => line.Id).Select(line => new SupplierReturnLineResponse(
                line.Id, line.GoodsReceiptLineId, line.ProductId,
                dbContext.Products.Where(product => product.Id == line.ProductId).Select(product => product.Code).First(),
                dbContext.Products.Where(product => product.Id == line.ProductId).Select(product => product.Name).First(),
                line.UnitOfMeasureId,
                dbContext.UnitsOfMeasure.Where(unit => unit.Id == line.UnitOfMeasureId).Select(unit => unit.Code).First(),
                dbContext.UnitsOfMeasure.Where(unit => unit.Id == line.UnitOfMeasureId).Select(unit => unit.QuantityScale).First(),
                dbContext.Set<GoodsReceiptLine>().Where(receiptLine => receiptLine.Id == line.GoodsReceiptLineId)
                    .Select(receiptLine => receiptLine.Quantity).First(),
                PostedReturnQuantity(dbContext, line.GoodsReceiptLineId),
                dbContext.Set<GoodsReceiptLine>().Where(receiptLine => receiptLine.Id == line.GoodsReceiptLineId)
                        .Select(receiptLine => receiptLine.Quantity).First()
                        - PostedReturnQuantity(dbContext, line.GoodsReceiptLineId) < 0m
                    ? 0m
                    : dbContext.Set<GoodsReceiptLine>().Where(receiptLine => receiptLine.Id == line.GoodsReceiptLineId)
                        .Select(receiptLine => receiptLine.Quantity).First()
                        - PostedReturnQuantity(dbContext, line.GoodsReceiptLineId),
                line.Quantity, line.UnitPrice,
                line.CreditedAmount
                    ?? decimal.Round(line.Quantity * line.UnitPrice, 2, MidpointRounding.AwayFromZero))).ToList()));

    /// <summary>
    /// Cumulative quantity posted, non-reversed <c>SupplierReturn</c> lines have returned against
    /// one receipt line, including the return being rendered itself when it is posted — a posted
    /// return's own quantity is part of the authoritative posted total, exactly like any other
    /// posted return against the same line.
    /// </summary>
    /// <remarks>
    /// Static and takes <paramref name="dbContext"/> as a parameter rather than closing over the
    /// repository instance: an instance method referenced from inside a client-evaluated
    /// projection makes EF Core treat <c>this</c> as a captured constant, which it refuses to
    /// translate.
    /// </remarks>
    private static decimal PostedReturnQuantity(
        ConstructionErpDbContext dbContext,
        Guid goodsReceiptLineId) =>
        dbContext.SupplierReturns
            .Where(supplierReturn => supplierReturn.Status == PurchasingDocumentStatus.Posted)
            .SelectMany(supplierReturn => supplierReturn.Lines)
            .Where(returnLine => returnLine.GoodsReceiptLineId == goodsReceiptLineId)
            .Sum(returnLine => (decimal?)returnLine.Quantity) ?? 0m;

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    private static InventoryOperationException Conflict(string message) =>
        new(OperationErrorKind.Conflict, InventoryErrorCodes.InvalidLifecycle, message);
}
