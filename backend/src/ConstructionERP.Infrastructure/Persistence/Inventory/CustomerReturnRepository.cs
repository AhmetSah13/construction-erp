using ConstructionERP.Application.Common;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace ConstructionERP.Infrastructure.Persistence.Inventory;

/// <summary>
/// EF Core persistence for customer returns.
/// </summary>
/// <remarks>
/// <para>
/// Posting takes locks in one fixed order: the return row, then its source sale, then the
/// referenced sale lines by ascending identifier, then the sale-owned receivable, and finally the
/// ADR-011 stock master and (product, warehouse) advisory locks taken by
/// <see cref="IStockMovementRepository.PostAsync"/>. Material-sale posting and reversal take the
/// sale and receivable locks in that same relative order, so the paths serialize rather than
/// deadlock.
/// </para>
/// <para>
/// A posted return writes two amounts that are deliberately independent, exactly like a supplier
/// return (ADR-011 INV-06 section 9.1). The receivable credit is the commercial figure inherited
/// from the source sale line, capped at the sale's outstanding receivable — the return-refund
/// decision gate settled this as credit-only, so exceeding the outstanding amount is refused
/// rather than triggering a cash refund. The stock re-entry is valued at the frozen cost the sale
/// line charged when it left the warehouse, mirroring <c>ProjectMaterialReturn</c> exactly, because
/// the return names an authoritative source line whose cost was already decided.
/// </para>
/// </remarks>
internal sealed class CustomerReturnRepository(
    ConstructionErpDbContext dbContext,
    IStockMovementRepository stockMovements) : ICustomerReturnRepository
{
    public async Task<PagedResult<CustomerReturnResponse>> SearchAsync(
        CustomerReturnSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = Filter(dbContext.CustomerReturns.AsNoTracking(), criteria);
        var totalCount = await query.CountAsync(cancellationToken);
        var items = await ToResponses(query
                .OrderByDescending(item => item.ReturnDate)
                .ThenByDescending(item => item.CreatedAtUtc))
            .Skip(criteria.Pagination.Skip)
            .Take(criteria.Pagination.PageSize)
            .ToListAsync(cancellationToken);
        return new(items, criteria.Pagination.Page, criteria.Pagination.PageSize, totalCount);
    }

    public Task<CustomerReturnResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        ToResponses(dbContext.CustomerReturns.AsNoTracking().Where(item => item.Id == id))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<CustomerReturn?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        dbContext.CustomerReturns.Include(item => item.Lines)
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

    public Task<bool> ReturnNumberExistsAsync(
        string returnNumber,
        CancellationToken cancellationToken = default) =>
        dbContext.CustomerReturns.AnyAsync(item => item.ReturnNumber == returnNumber, cancellationToken);

    public async Task<decimal> SumPostedQuantityForSaleLineAsync(
        Guid materialSaleLineId,
        Guid? excludingReturnId = null,
        CancellationToken cancellationToken = default) =>
        await PostedReturnLines(excludingReturnId)
            .Where(line => line.MaterialSaleLineId == materialSaleLineId)
            .SumAsync(line => line.Quantity, cancellationToken);

    public Task<bool> HasOpenDraftForCustomerAsync(
        Guid customerPartyId,
        CancellationToken cancellationToken = default) =>
        dbContext.CustomerReturns.AsNoTracking().AnyAsync(
            item => item.Status == SalesDocumentStatus.Draft && item.CustomerPartyId == customerPartyId,
            cancellationToken);

    public Task<bool> HasOpenDraftForProductAsync(
        Guid productId,
        CancellationToken cancellationToken = default) =>
        DraftLines().AnyAsync(line => line.ProductId == productId, cancellationToken);

    public Task<bool> HasOpenDraftForUnitOfMeasureAsync(
        Guid unitOfMeasureId,
        CancellationToken cancellationToken = default) =>
        DraftLines().AnyAsync(line => line.UnitOfMeasureId == unitOfMeasureId, cancellationToken);

    public Task<bool> HasOpenDraftForWarehouseAsync(
        Guid warehouseId,
        CancellationToken cancellationToken = default) =>
        dbContext.CustomerReturns.AsNoTracking().AnyAsync(
            item => item.Status == SalesDocumentStatus.Draft && item.WarehouseId == warehouseId,
            cancellationToken);

    public void Add(CustomerReturn customerReturn) => dbContext.CustomerReturns.Add(customerReturn);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);

    public async Task SaveUpdateAsync(
        CustomerReturn customerReturn,
        MaterialSale sourceSale,
        CustomerReturnDetails details,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(customerReturn);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var locked = await LockAndReloadReturnAsync(customerReturn.Id, cancellationToken);
        if (locked.Status != SalesDocumentStatus.Draft)
        {
            throw Conflict("Yalnızca taslak müşteri iadesi değiştirilebilir.");
        }

        locked.Update(sourceSale, details, utcNow);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task SavePostAsync(
        CustomerReturn customerReturn,
        DateTime postedAtUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(customerReturn);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await StockValuationLock.AcquireSharedAsync(dbContext.Database, cancellationToken);
        var locked = await LockAndReloadReturnAsync(customerReturn.Id, cancellationToken);
        if (locked.Status != SalesDocumentStatus.Draft)
        {
            throw Conflict("Yalnızca taslak müşteri iadesi post edilebilir.");
        }

        var sale = await LockSaleAsync(locked, cancellationToken);
        if (sale.Status != SalesDocumentStatus.Posted)
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.SourceSaleNotPosted,
                "Müşteri iadesi yalnızca post edilmiş bir satışa yapılabilir.");
        }

        await LockSaleLinesAsync(locked, cancellationToken);
        await EnsureRemainingReturnableAsync(locked, sale, cancellationToken);

        var receivable = await LockSaleReceivableAsync(sale, cancellationToken);

        // Decided under the sale-line locks taken above, so concurrent returns against the same
        // line cannot both read the same uncredited residual.
        var receivableCredits = await AllocateReceivableCreditsAsync(locked, sale, cancellationToken);
        var stockCosts = AllocateStockCosts(locked, sale);

        // Stock first, then the receivable credit: a return that cannot enter the warehouse must
        // not credit the customer, and the whole transaction rolls back either way.
        var inbound = await BuildInboundMovementsAsync(locked, sale, postedAtUtc, cancellationToken);
        await stockMovements.PostAsync(
            inbound,
            inbound.ToDictionary(
                movement => movement.Id,
                movement => StockCostIntent.Explicit(stockCosts[movement.SourceLineId])),
            cancellationToken);

        var total = receivableCredits.Values.Sum();
        await EnsureOutstandingReceivableAsync(receivable, total, cancellationToken);

        dbContext.FinancialMovements.Add(FinancialMovement.ForCustomerReturnCredit(
            locked.Id, locked.ReturnNumber, receivable, total, locked.ReturnDate, postedAtUtc));
        locked.Post(receivableCredits, stockCosts, postedAtUtc);

        await CommitAsync(transaction, "Bu müşteri iadesi daha önce post edilmiş.", cancellationToken);
    }

    public async Task SaveReversalAsync(
        CustomerReturn customerReturn,
        DateTime reversedAtUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(customerReturn);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await StockValuationLock.AcquireSharedAsync(dbContext.Database, cancellationToken);
        var locked = await LockAndReloadReturnAsync(customerReturn.Id, cancellationToken);
        if (locked.Status != SalesDocumentStatus.Posted)
        {
            throw Conflict("Bu müşteri iadesi daha önce ters çevrilmiş veya henüz post edilmemiş.");
        }

        var sale = await LockSaleAsync(locked, cancellationToken);
        var receivable = await LockSaleReceivableAsync(sale, cancellationToken);

        if (!locked.IsFullyCredited)
        {
            throw Conflict("Müşteri iadesinin post edilmiş alacak tutarı bulunamadı.");
        }

        var originals = await dbContext.StockMovements.AsNoTracking()
            .Where(movement => movement.SourceType == StockMovementSourceType.CustomerReturn
                               && movement.SourceDocumentId == locked.Id
                               && movement.ReversalOfStockMovementId == null)
            .OrderBy(movement => movement.SourceLineId)
            .ToListAsync(cancellationToken);
        if (originals.Count == 0)
        {
            throw Conflict("Müşteri iadesine bağlı stok hareketi bulunamadı.");
        }

        var reversals = originals.Select(original => StockMovement.CreateReversal(
            Guid.CreateVersion7(),
            original,
            StockMovementSourceType.CustomerReturn,
            locked.Id,
            original.Id,
            StockMovementSourceLeg.Primary,
            locked.ReturnDate,
            reversedAtUtc)).ToArray();

        // No intents: the counter cost entries put back exactly the value each original entry
        // took out, read from the persisted rows.
        await stockMovements.PostAsync(reversals, cancellationToken: cancellationToken);

        // The amount actually posted, read back from the lines — never recomputed, which would
        // drop the residual cent the allocation assigned.
        dbContext.FinancialMovements.Add(FinancialMovement.ForReversedCustomerReturnCredit(
            locked.Id, locked.ReturnNumber, receivable, locked.CreditedTotal, locked.ReturnDate, reversedAtUtc));
        locked.MarkReversed(reversedAtUtc);

        await CommitAsync(transaction, "Bu müşteri iadesi daha önce ters çevrilmiş.", cancellationToken);
    }

    private async Task<CustomerReturn> LockAndReloadReturnAsync(
        Guid customerReturnId,
        CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "CustomerReturns" WHERE "Id" = {customerReturnId} FOR UPDATE""",
            cancellationToken);

        foreach (var entry in dbContext.ChangeTracker.Entries<CustomerReturnLine>()
                     .Where(entry => entry.Entity.CustomerReturnId == customerReturnId).ToList())
        {
            entry.State = EntityState.Detached;
        }

        foreach (var entry in dbContext.ChangeTracker.Entries<CustomerReturn>()
                     .Where(entry => entry.Entity.Id == customerReturnId).ToList())
        {
            entry.State = EntityState.Detached;
        }

        return await dbContext.CustomerReturns.Include(item => item.Lines)
            .FirstAsync(item => item.Id == customerReturnId, cancellationToken);
    }

    private async Task<MaterialSale> LockSaleAsync(
        CustomerReturn customerReturn,
        CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "MaterialSales" WHERE "Id" = {customerReturn.MaterialSaleId} FOR UPDATE""",
            cancellationToken);
        var sale = await dbContext.MaterialSales.Include(item => item.Lines)
            .FirstOrDefaultAsync(item => item.Id == customerReturn.MaterialSaleId, cancellationToken)
            ?? throw Conflict("Müşteri iadesinin kaynak satışı bulunamadı.");
        await dbContext.Entry(sale).ReloadAsync(cancellationToken);
        await dbContext.Entry(sale).Collection(item => item.Lines).LoadAsync(cancellationToken);
        return sale;
    }

    private async Task LockSaleLinesAsync(
        CustomerReturn customerReturn,
        CancellationToken cancellationToken)
    {
        foreach (var lineId in customerReturn.Lines
                     .Select(line => line.MaterialSaleLineId).Distinct().Order())
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""SELECT 1 FROM "MaterialSaleLines" WHERE "Id" = {lineId} FOR UPDATE""",
                cancellationToken);
        }
    }

    private async Task<CustomerReceivable> LockSaleReceivableAsync(
        MaterialSale sale, CancellationToken cancellationToken)
    {
        if (sale.CustomerReceivableId is not { } receivableId)
        {
            throw Conflict("Satışa bağlı alacak bulunamadı.");
        }

        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "CustomerReceivables" WHERE "Id" = {receivableId} FOR UPDATE""",
            cancellationToken);
        var receivable = await dbContext.CustomerReceivables.FirstAsync(
            item => item.Id == receivableId, cancellationToken);

        if (receivable.Status != ReceivableStatus.Posted
            || receivable.SourceType != CustomerReceivableSourceType.MaterialSale
            || receivable.SourceDocumentId != sale.Id)
        {
            throw Conflict("Satışa bağlı alacak geçerli durumda değil.");
        }

        return receivable;
    }

    private async Task EnsureRemainingReturnableAsync(
        CustomerReturn customerReturn,
        MaterialSale sale,
        CancellationToken cancellationToken)
    {
        var saleLines = sale.Lines.ToDictionary(line => line.Id);

        foreach (var line in customerReturn.Lines.OrderBy(line => line.MaterialSaleLineId))
        {
            if (!saleLines.TryGetValue(line.MaterialSaleLineId, out var saleLine))
            {
                throw Conflict("İade satırı kaynak satışın bir satırına ait değil.");
            }

            var alreadyReturned = await PostedReturnLines(customerReturn.Id)
                .Where(posted => posted.MaterialSaleLineId == line.MaterialSaleLineId)
                .SumAsync(posted => posted.Quantity, cancellationToken);
            var remaining = saleLine.Quantity - alreadyReturned;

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
    /// Decides the receivable credit each return line receives, independently per source sale
    /// line, so partial returns can never over- or under-credit that line's rounded total — the
    /// same residual discipline INV-05C established for supplier returns.
    /// </summary>
    private async Task<Dictionary<Guid, decimal>> AllocateReceivableCreditsAsync(
        CustomerReturn customerReturn,
        MaterialSale sale,
        CancellationToken cancellationToken)
    {
        var saleLines = sale.Lines.ToDictionary(line => line.Id);
        var allocations = new Dictionary<Guid, decimal>();

        foreach (var line in customerReturn.Lines.OrderBy(line => line.MaterialSaleLineId))
        {
            if (!saleLines.TryGetValue(line.MaterialSaleLineId, out var saleLine))
            {
                throw Conflict("İade satırı kaynak satışın bir satırına ait değil.");
            }

            var postedLines = PostedReturnLines(customerReturn.Id)
                .Where(posted => posted.MaterialSaleLineId == line.MaterialSaleLineId);
            var creditedSoFar = await postedLines
                .SumAsync(posted => (decimal?)posted.CreditedAmount, cancellationToken) ?? 0m;
            var returnedSoFar = await postedLines
                .SumAsync(posted => (decimal?)posted.Quantity, cancellationToken) ?? 0m;

            var saleLineTotal = decimal.Round(
                saleLine.Quantity * saleLine.UnitPrice, 2, MidpointRounding.AwayFromZero);
            var uncredited = Math.Max(saleLineTotal - creditedSoFar, 0m);

            allocations[line.Id] = returnedSoFar + line.Quantity == saleLine.Quantity
                ? uncredited
                : Math.Min(line.IndicativeLineTotal, uncredited);
        }

        return allocations;
    }

    /// <summary>
    /// Decides the stock value each return line recovers, independently per source sale line,
    /// mirroring <c>ProjectMaterialReturn</c>'s residual rule exactly (ADR-011 INV-06 section 7):
    /// the return that completes the sold quantity takes the whole remaining frozen line cost.
    /// </summary>
    private static Dictionary<Guid, decimal> AllocateStockCosts(
        CustomerReturn customerReturn,
        MaterialSale sale)
    {
        var saleLines = sale.Lines.ToDictionary(line => line.Id);
        var allocations = new Dictionary<Guid, decimal>();
        var creditedSoFarByLine = new Dictionary<Guid, decimal>();
        var returnedSoFarByLine = new Dictionary<Guid, decimal>();

        foreach (var saleLine in sale.Lines)
        {
            creditedSoFarByLine[saleLine.Id] = 0m;
            returnedSoFarByLine[saleLine.Id] = 0m;
        }

        foreach (var line in customerReturn.Lines.OrderBy(line => line.MaterialSaleLineId))
        {
            if (!saleLines.TryGetValue(line.MaterialSaleLineId, out var saleLine))
            {
                throw new InventoryOperationException(
                    OperationErrorKind.Conflict,
                    InventoryErrorCodes.InvalidLifecycle,
                    "İade satırı kaynak satışın bir satırına ait değil.");
            }

            var uncredited = Math.Max((saleLine.LineCost ?? 0m) - creditedSoFarByLine[saleLine.Id], 0m);
            var returnedSoFar = returnedSoFarByLine[saleLine.Id];

            var creditedCost = returnedSoFar + line.Quantity == saleLine.Quantity
                ? uncredited
                : Math.Min(line.IndicativeLineCost, uncredited);

            allocations[line.Id] = creditedCost;
            creditedSoFarByLine[saleLine.Id] += creditedCost;
            returnedSoFarByLine[saleLine.Id] += line.Quantity;
        }

        return allocations;
    }

    private async Task EnsureOutstandingReceivableAsync(
        CustomerReceivable receivable,
        decimal creditAmount,
        CancellationToken cancellationToken)
    {
        var outstanding = await dbContext.FinancialMovements.AsNoTracking()
            .Where(movement => movement.CustomerReceivableId == receivable.Id)
            .SumAsync(movement => movement.SignedAmount, cancellationToken);

        if (creditAmount > outstanding)
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.InsufficientReceivable,
                "Satışın kalan alacağı iade tutarından az. "
                + $"Kalan alacak: {outstanding} {receivable.Currency}.");
        }
    }

    private async Task<IReadOnlyCollection<StockMovement>> BuildInboundMovementsAsync(
        CustomerReturn customerReturn,
        MaterialSale sale,
        DateTime postedAtUtc,
        CancellationToken cancellationToken)
    {
        var productIds = customerReturn.Lines.Select(line => line.ProductId).Distinct().Order().ToArray();
        var products = await dbContext.Products.Where(product => productIds.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, cancellationToken);
        var unitIds = customerReturn.Lines.Select(line => line.UnitOfMeasureId).Distinct().Order().ToArray();
        var units = await dbContext.UnitsOfMeasure.Where(unit => unitIds.Contains(unit.Id))
            .ToDictionaryAsync(unit => unit.Id, cancellationToken);
        var warehouse = await dbContext.Warehouses.FirstOrDefaultAsync(
            item => item.Id == sale.WarehouseId, cancellationToken);
        if (warehouse is null)
        {
            throw new InventoryOperationException(OperationErrorKind.Validation,
                InventoryErrorCodes.ArchivedWarehouse, "Seçilen depo bulunamadı.");
        }

        return customerReturn.Lines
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
                    StockMovementDirection.In, StockMovementKind.CustomerReturn,
                    StockMovementSourceType.CustomerReturn, customerReturn.Id, line.Id,
                    StockMovementSourceLeg.Primary, customerReturn.ReturnDate, postedAtUtc);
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

    private IQueryable<CustomerReturnLine> PostedReturnLines(Guid? excludingReturnId) =>
        dbContext.CustomerReturns.AsNoTracking()
            .Where(item => item.Status == SalesDocumentStatus.Posted
                          && (excludingReturnId == null || item.Id != excludingReturnId))
            .SelectMany(item => item.Lines);

    private IQueryable<CustomerReturnLine> DraftLines() =>
        dbContext.CustomerReturns.AsNoTracking()
            .Where(item => item.Status == SalesDocumentStatus.Draft)
            .SelectMany(item => item.Lines);

    private static IQueryable<CustomerReturn> Filter(
        IQueryable<CustomerReturn> query,
        CustomerReturnSearchCriteria criteria)
    {
        if (criteria.Status is { } status) query = query.Where(item => item.Status == status);
        if (criteria.MaterialSaleId is { } sale) query = query.Where(item => item.MaterialSaleId == sale);
        if (criteria.CustomerPartyId is { } customer) query = query.Where(item => item.CustomerPartyId == customer);
        if (criteria.WarehouseId is { } warehouse) query = query.Where(item => item.WarehouseId == warehouse);
        if (criteria.FromDate is { } from) query = query.Where(item => item.ReturnDate >= from);
        if (criteria.ToDate is { } to) query = query.Where(item => item.ReturnDate <= to);
        return query;
    }

    private IQueryable<CustomerReturnResponse> ToResponses(IQueryable<CustomerReturn> query) =>
        query.AsSplitQuery().Select(item => new CustomerReturnResponse(
            item.Id, item.ReturnNumber, item.MaterialSaleId,
            dbContext.MaterialSales.Where(sale => sale.Id == item.MaterialSaleId)
                .Select(sale => sale.SaleNumber).First(),
            item.CustomerPartyId,
            dbContext.Parties.Where(party => party.Id == item.CustomerPartyId)
                .Select(party => party.DisplayName).First(),
            item.WarehouseId,
            dbContext.Warehouses.Where(warehouse => warehouse.Id == item.WarehouseId)
                .Select(warehouse => warehouse.Code).First(),
            dbContext.Warehouses.Where(warehouse => warehouse.Id == item.WarehouseId)
                .Select(warehouse => warehouse.Name).First(),
            item.ReturnDate, item.Note, item.Status,
            item.Lines.Sum(line => line.CreditedAmount ?? Math.Round(line.Quantity * line.UnitPrice, 2)),
            item.Lines.Sum(line => line.CreditedCost ?? 0m),
            item.CreatedAtUtc, item.UpdatedAtUtc, item.PostedAtUtc, item.ReversedAtUtc,
            item.Lines.OrderBy(line => line.Id).Select(line => new CustomerReturnLineResponse(
                line.Id, line.MaterialSaleLineId, line.ProductId,
                dbContext.Products.Where(product => product.Id == line.ProductId).Select(product => product.Code).First(),
                dbContext.Products.Where(product => product.Id == line.ProductId).Select(product => product.Name).First(),
                line.UnitOfMeasureId,
                dbContext.UnitsOfMeasure.Where(unit => unit.Id == line.UnitOfMeasureId).Select(unit => unit.Code).First(),
                dbContext.UnitsOfMeasure.Where(unit => unit.Id == line.UnitOfMeasureId).Select(unit => unit.QuantityScale).First(),
                dbContext.Set<MaterialSaleLine>().Where(saleLine => saleLine.Id == line.MaterialSaleLineId)
                    .Select(saleLine => saleLine.Quantity).First(),
                PostedReturnQuantity(dbContext, line.MaterialSaleLineId),
                dbContext.Set<MaterialSaleLine>().Where(saleLine => saleLine.Id == line.MaterialSaleLineId)
                        .Select(saleLine => saleLine.Quantity).First()
                        - PostedReturnQuantity(dbContext, line.MaterialSaleLineId) < 0m
                    ? 0m
                    : dbContext.Set<MaterialSaleLine>().Where(saleLine => saleLine.Id == line.MaterialSaleLineId)
                        .Select(saleLine => saleLine.Quantity).First()
                        - PostedReturnQuantity(dbContext, line.MaterialSaleLineId),
                line.Quantity, line.UnitPrice, line.UnitCost,
                line.CreditedAmount, line.CreditedCost)).ToList()));

    private static decimal PostedReturnQuantity(
        ConstructionErpDbContext dbContext,
        Guid materialSaleLineId) =>
        dbContext.CustomerReturns
            .Where(item => item.Status == SalesDocumentStatus.Posted)
            .SelectMany(item => item.Lines)
            .Where(returnLine => returnLine.MaterialSaleLineId == materialSaleLineId)
            .Sum(returnLine => (decimal?)returnLine.Quantity) ?? 0m;

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    private static InventoryOperationException Conflict(string message) =>
        new(OperationErrorKind.Conflict, InventoryErrorCodes.InvalidLifecycle, message);
}
