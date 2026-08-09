using ConstructionERP.Application.Common;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Inventory;
using ConstructionERP.Domain.Parties;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ConstructionERP.Infrastructure.Persistence.Inventory;

internal sealed class GoodsReceiptRepository(
    ConstructionErpDbContext dbContext,
    IStockMovementRepository stockMovements) : IGoodsReceiptRepository
{
    public async Task<PagedResult<GoodsReceiptResponse>> SearchAsync(
        GoodsReceiptSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        var query = Filter(dbContext.GoodsReceipts.AsNoTracking(), criteria);
        var totalCount = await query.CountAsync(cancellationToken);
        var items = await ToResponses(query
                .OrderByDescending(receipt => receipt.ReceiptDate)
                .ThenByDescending(receipt => receipt.CreatedAtUtc))
            .Skip(criteria.Pagination.Skip)
            .Take(criteria.Pagination.PageSize)
            .ToListAsync(cancellationToken);
        return new(items, criteria.Pagination.Page, criteria.Pagination.PageSize, totalCount);
    }

    public Task<GoodsReceiptResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        ToResponses(dbContext.GoodsReceipts.AsNoTracking().Where(receipt => receipt.Id == id))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<GoodsReceipt?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        dbContext.GoodsReceipts.Include(receipt => receipt.Lines)
            .FirstOrDefaultAsync(receipt => receipt.Id == id, cancellationToken);

    public Task<bool> ReceiptNumberExistsAsync(string receiptNumber, CancellationToken cancellationToken = default) =>
        dbContext.GoodsReceipts.AnyAsync(receipt => receipt.ReceiptNumber == receiptNumber, cancellationToken);

    public Task<bool> HasOpenDraftForSupplierAsync(Guid supplierPartyId, CancellationToken cancellationToken = default) =>
        dbContext.GoodsReceipts.AsNoTracking().AnyAsync(receipt =>
            receipt.Status == PurchasingDocumentStatus.Draft && receipt.SupplierPartyId == supplierPartyId,
            cancellationToken);

    public Task<bool> HasOpenDraftForProductAsync(Guid productId, CancellationToken cancellationToken = default) =>
        DraftLines().AnyAsync(line => line.ProductId == productId, cancellationToken);

    public Task<bool> HasOpenDraftForUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken = default) =>
        DraftLines().AnyAsync(line => line.UnitOfMeasureId == unitOfMeasureId, cancellationToken);

    public Task<bool> HasOpenDraftForWarehouseAsync(Guid warehouseId, CancellationToken cancellationToken = default) =>
        dbContext.GoodsReceipts.AsNoTracking().AnyAsync(receipt =>
            receipt.Status == PurchasingDocumentStatus.Draft && receipt.WarehouseId == warehouseId,
            cancellationToken);

    public void Add(GoodsReceipt receipt) => dbContext.GoodsReceipts.Add(receipt);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);

    public async Task SaveUpdateAsync(
        GoodsReceipt receipt,
        GoodsReceiptDetails details,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(receipt);

        // Same lock as posting and reversal, taken before the entity is mutated: the service's
        // earlier status read was unlocked, so a post that committed in between must be seen
        // here rather than silently overwritten.
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var locked = await LockAndReloadReceiptAsync(receipt.Id, cancellationToken);
        if (locked.Status != PurchasingDocumentStatus.Draft)
        {
            throw Conflict("Yalnızca taslak mal kabulü değiştirilebilir.");
        }

        locked.Update(details, utcNow);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task SavePostAsync(
        GoodsReceipt receipt,
        DateTime postedAtUtc,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await StockValuationLock.AcquireSharedAsync(dbContext.Database, cancellationToken);
        var locked = await LockAndReloadReceiptAsync(receipt.Id, cancellationToken);
        if (locked.Status != PurchasingDocumentStatus.Draft)
        {
            throw Conflict("Yalnızca taslak mal kabulü post edilebilir.");
        }

        await ValidateLockedSupplierAsync(locked.SupplierPartyId, cancellationToken);
        var movements = await BuildPostMovementsAsync(locked, postedAtUtc, cancellationToken);

        // The line's already-rounded total is the inbound value: purchasing needs no new field,
        // and Inventory and Finance therefore reconcile to the cent for this document (I5).
        var lineTotals = locked.Lines.ToDictionary(line => line.Id, line => line.LineTotal);
        await stockMovements.PostAsync(
            movements,
            movements.ToDictionary(
                movement => movement.Id,
                movement => StockCostIntent.Explicit(lineTotals[movement.SourceLineId])),
            cancellationToken);

        var expenseId = Guid.CreateVersion7();
        var expense = Expense.CreatePostedPurchaseReceipt(
            expenseId,
            locked.Id,
            locked.SupplierPartyId,
            locked.ReceiptDate,
            locked.TotalAmount,
            locked.ReceiptNumber,
            postedAtUtc);
        locked.Post(expenseId, postedAtUtc);
        dbContext.Expenses.Add(expense);
        dbContext.FinancialMovements.Add(FinancialMovement.ForPostedExpense(expense, postedAtUtc));

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            throw Conflict("Bu mal kabulü daha önce post edilmiş.");
        }
    }

    public async Task SaveReversalAsync(
        GoodsReceipt receipt,
        DateTime reversedAtUtc,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await StockValuationLock.AcquireSharedAsync(dbContext.Database, cancellationToken);
        var locked = await LockAndReloadReceiptAsync(receipt.Id, cancellationToken);
        if (locked.Status != PurchasingDocumentStatus.Posted)
        {
            throw Conflict("Bu mal kabulü daha önce ters çevrilmiş veya henüz post edilmemiş.");
        }

        if (await dbContext.SupplierReturns.AsNoTracking().AnyAsync(item =>
                item.GoodsReceiptId == locked.Id && item.Status == PurchasingDocumentStatus.Posted,
                cancellationToken))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.ActiveSupplierReturn,
                "Post edilmiş tedarikçi iadeleri ters çevrilmeden mal kabulü ters çevrilemez.");
        }

        if (locked.ExpenseId is not { } expenseId)
        {
            throw Conflict("Mal kabulüne bağlı gider bulunamadı.");
        }

        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "Expenses" WHERE "Id" = {expenseId} FOR UPDATE""",
            cancellationToken);
        var expense = await dbContext.Expenses.FirstAsync(item => item.Id == expenseId, cancellationToken);
        await dbContext.Entry(expense).ReloadAsync(cancellationToken);
        if (expense.Status != ExpenseStatus.Posted
            || expense.SourceType != ExpenseSourceType.PurchaseReceipt
            || expense.SourceDocumentId != locked.Id)
        {
            throw Conflict("Mal kabulüne bağlı gider geçerli durumda değil.");
        }

        if (await dbContext.SupplierPayments.AsNoTracking().AnyAsync(payment =>
                payment.ExpenseId == expenseId && payment.Status != PaymentStatus.Reversed,
                cancellationToken))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.ActiveSupplierPayment,
                "Mal kabulüne bağlı ters çevrilmemiş tedarikçi ödemeleri var.");
        }

        var originals = await dbContext.StockMovements.AsNoTracking()
            .Where(movement => movement.SourceType == StockMovementSourceType.PurchaseReceipt
                && movement.SourceDocumentId == locked.Id
                && movement.ReversalOfStockMovementId == null)
            .OrderBy(movement => movement.SourceLineId)
            .ToListAsync(cancellationToken);
        if (originals.Count == 0)
        {
            throw Conflict("Mal kabulüne bağlı stok hareketi bulunamadı.");
        }

        var reversals = originals.Select(original => StockMovement.CreateReversal(
            Guid.CreateVersion7(),
            original,
            StockMovementSourceType.PurchaseReceipt,
            locked.Id,
            original.Id,
            StockMovementSourceLeg.Primary,
            locked.ReceiptDate,
            reversedAtUtc)).ToArray();

        // No intents: a reversal gives back the persisted value of the entry it cancels, never a
        // figure recomputed from a price that later purchases may have moved.
        await stockMovements.PostAsync(reversals, cancellationToken: cancellationToken);

        expense.MarkReversed(reversedAtUtc);
        var reversalId = Guid.CreateVersion7();
        var reversalExpense = Expense.CreateReversal(
            reversalId,
            expense,
            Expense.GenerateExpenseNumber(reversedAtUtc, reversalId),
            reversedAtUtc);
        locked.MarkReversed(reversedAtUtc);
        dbContext.Expenses.Add(reversalExpense);
        dbContext.FinancialMovements.Add(
            FinancialMovement.ForReversedExpense(expense, reversalExpense, reversedAtUtc));

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            throw Conflict("Bu mal kabulü daha önce ters çevrilmiş.");
        }
    }

    /// <summary>
    /// Takes the receipt's row lock and returns the aggregate as it exists under that lock.
    /// </summary>
    /// <remarks>
    /// Everything the caller read before the lock is a guess. Reloading the tracked graph in
    /// place is not enough: a concurrent draft update replaces line rows outright, and
    /// <c>Collection(...).Load()</c> merges query results into the existing navigation without
    /// evicting lines that have since been deleted. The pre-lock snapshot is therefore detached
    /// and the aggregate re-read, so posting and reversal always act on the committed lines.
    /// </remarks>
    private async Task<GoodsReceipt> LockAndReloadReceiptAsync(
        Guid receiptId,
        CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "GoodsReceipts" WHERE "Id" = {receiptId} FOR UPDATE""",
            cancellationToken);

        foreach (var entry in dbContext.ChangeTracker.Entries<GoodsReceiptLine>()
                     .Where(entry => entry.Entity.GoodsReceiptId == receiptId).ToList())
        {
            entry.State = EntityState.Detached;
        }

        foreach (var entry in dbContext.ChangeTracker.Entries<GoodsReceipt>()
                     .Where(entry => entry.Entity.Id == receiptId).ToList())
        {
            entry.State = EntityState.Detached;
        }

        return await dbContext.GoodsReceipts.Include(item => item.Lines)
            .FirstAsync(item => item.Id == receiptId, cancellationToken);
    }

    private async Task ValidateLockedSupplierAsync(Guid supplierId, CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "Parties" WHERE "Id" = {supplierId} FOR SHARE""",
            cancellationToken);
        var valid = await dbContext.Parties.AsNoTracking().AnyAsync(party =>
            party.Id == supplierId && !party.IsArchived
            && party.RoleAssignments.Any(role => role.Role == PartyRole.Supplier), cancellationToken);
        if (!valid)
        {
            throw new InventoryOperationException(
                OperationErrorKind.Validation,
                InventoryErrorCodes.ArchivedSupplier,
                "Seçilen tedarikçi aktif değil veya Supplier rolüne sahip değil.");
        }
    }

    private async Task<IReadOnlyCollection<StockMovement>> BuildPostMovementsAsync(
        GoodsReceipt receipt,
        DateTime postedAtUtc,
        CancellationToken cancellationToken)
    {
        var productIds = receipt.Lines.Select(line => line.ProductId).Distinct().Order().ToArray();
        var products = await dbContext.Products.Where(product => productIds.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, cancellationToken);
        var unitIds = receipt.Lines.Select(line => line.UnitOfMeasureId).Distinct().Order().ToArray();
        var units = await dbContext.UnitsOfMeasure.Where(unit => unitIds.Contains(unit.Id))
            .ToDictionaryAsync(unit => unit.Id, cancellationToken);
        var warehouse = await dbContext.Warehouses.FirstOrDefaultAsync(
            item => item.Id == receipt.WarehouseId, cancellationToken);
        if (warehouse is null)
        {
            throw new InventoryOperationException(OperationErrorKind.Validation,
                InventoryErrorCodes.ArchivedWarehouse, "Seçilen depo bulunamadı.");
        }

        return receipt.Lines.OrderBy(line => line.ProductId).ThenBy(line => line.Id).Select(line =>
        {
            if (!products.TryGetValue(line.ProductId, out var product)
                || !units.TryGetValue(line.UnitOfMeasureId, out var unit))
            {
                throw new InventoryOperationException(OperationErrorKind.Validation,
                    InventoryErrorCodes.ArchivedProduct, "Mal kabulü satırındaki ürün veya ölçü birimi bulunamadı.");
            }

            return StockMovement.Create(
                Guid.CreateVersion7(), product, unit, warehouse, line.Quantity,
                StockMovementDirection.In, StockMovementKind.Purchase,
                StockMovementSourceType.PurchaseReceipt, receipt.Id, line.Id,
                StockMovementSourceLeg.Primary, receipt.ReceiptDate, postedAtUtc);
        }).ToArray();
    }

    private IQueryable<GoodsReceiptLine> DraftLines() =>
        dbContext.GoodsReceipts.AsNoTracking()
            .Where(receipt => receipt.Status == PurchasingDocumentStatus.Draft)
            .SelectMany(receipt => receipt.Lines);

    private static IQueryable<GoodsReceipt> Filter(
        IQueryable<GoodsReceipt> query,
        GoodsReceiptSearchCriteria criteria)
    {
        if (criteria.Status is { } status) query = query.Where(item => item.Status == status);
        if (criteria.SupplierPartyId is { } supplier) query = query.Where(item => item.SupplierPartyId == supplier);
        if (criteria.WarehouseId is { } warehouse) query = query.Where(item => item.WarehouseId == warehouse);
        if (criteria.FromDate is { } from) query = query.Where(item => item.ReceiptDate >= from);
        if (criteria.ToDate is { } to) query = query.Where(item => item.ReceiptDate <= to);
        return query;
    }

    // Split query: the correlated SupplierReturns-join-SupplierReturnLines Sum() inside the
    // Lines projection cannot be inlined alongside the other per-line scalar subqueries, so EF
    // Core issues it as a separate command per row while the outer reader is still open. On
    // Npgsql, without MARS, that raises NpgsqlOperationInProgressException ("a command is
    // already in progress"). AsSplitQuery makes EF Core run each correlated subquery as its own
    // sequential round trip instead of trying to interleave them on one open reader.
    private IQueryable<GoodsReceiptResponse> ToResponses(IQueryable<GoodsReceipt> query) =>
        query.AsSplitQuery().Select(receipt => new GoodsReceiptResponse(
            receipt.Id, receipt.ReceiptNumber, receipt.SupplierPartyId,
            dbContext.Parties.Where(party => party.Id == receipt.SupplierPartyId)
                .Select(party => party.DisplayName).First(),
            receipt.WarehouseId,
            dbContext.Warehouses.Where(warehouse => warehouse.Id == receipt.WarehouseId)
                .Select(warehouse => warehouse.Code).First(),
            dbContext.Warehouses.Where(warehouse => warehouse.Id == receipt.WarehouseId)
                .Select(warehouse => warehouse.Name).First(),
            receipt.ReceiptDate, receipt.Currency, receipt.ExternalInvoiceNumber,
            receipt.ExternalDispatchNumber, receipt.ExternalOrderReference, receipt.Note,
            receipt.Status,
            receipt.Lines.Sum(line => Math.Round(line.Quantity * line.UnitPrice, 2)),
            receipt.ExpenseId,
            receipt.CreatedAtUtc, receipt.UpdatedAtUtc, receipt.PostedAtUtc, receipt.ReversedAtUtc,
            receipt.Lines.OrderBy(line => line.Id).Select(line => new GoodsReceiptLineResponse(
                line.Id, line.ProductId,
                dbContext.Products.Where(product => product.Id == line.ProductId).Select(product => product.Code).First(),
                dbContext.Products.Where(product => product.Id == line.ProductId).Select(product => product.Name).First(),
                line.UnitOfMeasureId,
                dbContext.UnitsOfMeasure.Where(unit => unit.Id == line.UnitOfMeasureId).Select(unit => unit.Code).First(),
                dbContext.UnitsOfMeasure.Where(unit => unit.Id == line.UnitOfMeasureId).Select(unit => unit.QuantityScale).First(),
                line.Quantity, line.UnitPrice,
                decimal.Round(line.Quantity * line.UnitPrice, 2, MidpointRounding.AwayFromZero),
                PostedReturnQuantity(dbContext, line.Id),
                line.Quantity - PostedReturnQuantity(dbContext, line.Id) < 0m
                    ? 0m
                    : line.Quantity - PostedReturnQuantity(dbContext, line.Id))).ToList()));

    /// <summary>
    /// Cumulative quantity posted, non-reversed <c>SupplierReturn</c> lines have returned against
    /// one receipt line. Mirrors <see cref="SupplierReturnRepository.SumPostedQuantityForReceiptLineAsync"/>
    /// so the two response projections agree.
    /// </summary>
    /// <remarks>
    /// Static and takes <paramref name="dbContext"/> as a parameter rather than closing over the
    /// repository instance: an instance method referenced from inside a client-evaluated
    /// projection makes EF Core treat <c>this</c> as a captured constant, which it refuses to
    /// translate (see the "client projection contains a reference to a constant expression"
    /// diagnostic this fixes).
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
