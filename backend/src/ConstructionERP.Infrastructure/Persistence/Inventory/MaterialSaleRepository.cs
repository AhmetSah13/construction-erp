using ConstructionERP.Application.Common;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Inventory;
using ConstructionERP.Domain.Parties;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace ConstructionERP.Infrastructure.Persistence.Inventory;

/// <summary>
/// EF Core persistence for material sales.
/// </summary>
/// <remarks>
/// <para>
/// Posting takes locks in the order: the global valuation lock shared, the sale row, the customer
/// party row, the project row (when the sale names one), the financial account row (when the sale
/// collects cash), then the existing ADR-011 stock master and <c>(product, warehouse)</c> advisory
/// locks taken by <see cref="IStockMovementRepository.PostAsync"/>. Stock is written before the
/// receivable and collection, so a negative-stock refusal leaves no partial Finance effect.
/// </para>
/// <para>
/// Cost of goods sold is never supplied by this repository: an outbound movement with no cost
/// intent consumes the pair's moving weighted average inside
/// <see cref="IStockMovementRepository.PostAsync"/>, exactly like a project material issue. This
/// repository only reads back what was actually charged and freezes it on the posted line.
/// </para>
/// <para>
/// Reversal reverses, in one transaction: this sale's own immediate collection (if it posted one),
/// the receivable it raised, and its stock movements — restoring exactly what the sale created.
/// It refuses while an active posted <see cref="CustomerReturn"/> still references the sale, or
/// while a posted collection this sale did not create still targets its receivable, mirroring how
/// goods-receipt reversal defers to supplier returns and payments it does not own.
/// </para>
/// </remarks>
internal sealed class MaterialSaleRepository(
    ConstructionErpDbContext dbContext,
    IStockMovementRepository stockMovements) : IMaterialSaleRepository
{
    public async Task<PagedResult<MaterialSaleResponse>> SearchAsync(
        MaterialSaleSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = Filter(dbContext.MaterialSales.AsNoTracking(), criteria);
        var totalCount = await query.CountAsync(cancellationToken);
        var items = await ToResponses(query
                .OrderByDescending(item => item.SaleDate)
                .ThenByDescending(item => item.CreatedAtUtc))
            .Skip(criteria.Pagination.Skip)
            .Take(criteria.Pagination.PageSize)
            .ToListAsync(cancellationToken);
        return new(items, criteria.Pagination.Page, criteria.Pagination.PageSize, totalCount);
    }

    public Task<MaterialSaleResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        ToResponses(dbContext.MaterialSales.AsNoTracking().Where(item => item.Id == id))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<MaterialSale?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        dbContext.MaterialSales.Include(sale => sale.Lines)
            .FirstOrDefaultAsync(sale => sale.Id == id, cancellationToken);

    public Task<bool> SaleNumberExistsAsync(
        string saleNumber,
        CancellationToken cancellationToken = default) =>
        dbContext.MaterialSales.AnyAsync(sale => sale.SaleNumber == saleNumber, cancellationToken);

    public Task<bool> HasOpenDraftForCustomerAsync(
        Guid customerPartyId,
        CancellationToken cancellationToken = default) =>
        dbContext.MaterialSales.AsNoTracking().AnyAsync(
            sale => sale.Status == SalesDocumentStatus.Draft && sale.CustomerPartyId == customerPartyId,
            cancellationToken);

    public Task<bool> HasOpenDraftForProjectAsync(
        Guid projectId,
        CancellationToken cancellationToken = default) =>
        dbContext.MaterialSales.AsNoTracking().AnyAsync(
            sale => sale.Status == SalesDocumentStatus.Draft && sale.ProjectId == projectId,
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
        dbContext.MaterialSales.AsNoTracking().AnyAsync(
            sale => sale.Status == SalesDocumentStatus.Draft && sale.WarehouseId == warehouseId,
            cancellationToken);

    public void Add(MaterialSale sale) => dbContext.MaterialSales.Add(sale);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);

    public async Task SaveUpdateAsync(
        MaterialSale sale,
        MaterialSaleDetails details,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sale);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var locked = await LockAndReloadSaleAsync(sale.Id, cancellationToken);
        if (locked.Status != SalesDocumentStatus.Draft)
        {
            throw Conflict("Yalnızca taslak malzeme satışı değiştirilebilir.");
        }

        locked.Update(details, utcNow);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task SavePostAsync(
        MaterialSale sale,
        DateTime postedAtUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sale);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await StockValuationLock.AcquireSharedAsync(dbContext.Database, cancellationToken);

        var locked = await LockAndReloadSaleAsync(sale.Id, cancellationToken);
        if (locked.Status != SalesDocumentStatus.Draft)
        {
            throw Conflict("Yalnızca taslak malzeme satışı post edilebilir.");
        }

        if (!await dbContext.StockValuationOpenings.AsNoTracking().AnyAsync(
                opening => opening.Status == StockDocumentStatus.Posted, cancellationToken))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.ValuationNotActivated,
                "Stok değerleme başlatılmadı. Önce açılış değerlemesi post edilmelidir.");
        }

        await LockCustomerAsync(locked.CustomerPartyId, cancellationToken);
        if (locked.ProjectId is { } projectId)
        {
            await LockProjectAsync(projectId, cancellationToken);
        }

        FinancialAccount? account = null;
        if (locked.FinancialAccountId is { } financialAccountId)
        {
            account = await LockFinancialAccountAsync(financialAccountId, cancellationToken);
        }

        var outbound = await BuildOutboundMovementsAsync(locked, postedAtUtc, cancellationToken);
        var costEntries = await stockMovements.PostAsync(outbound, cancellationToken: cancellationToken);
        var costByLineId = BuildCostByLine(locked, outbound, costEntries);

        var receivable = CustomerReceivable.CreatePostedMaterialSale(
            Guid.CreateVersion7(), locked.Id, locked.CustomerPartyId, locked.ProjectId, locked.SaleDate,
            locked.TotalAmount, locked.SaleNumber, postedAtUtc);
        dbContext.CustomerReceivables.Add(receivable);
        dbContext.FinancialMovements.Add(FinancialMovement.ForPostedReceivable(receivable, postedAtUtc));

        Guid? collectionId = null;
        if (locked.CashAmount > 0m)
        {
            if (account is null)
            {
                throw Conflict("Nakit tahsilat için kasa/banka hesabı bulunamadı.");
            }

            var collectionId2 = Guid.CreateVersion7();
            var collectionNumber = CustomerCollection.GenerateCollectionNumber(postedAtUtc, collectionId2);
            var collection = CustomerCollection.CreateDraft(
                collectionId2,
                new CustomerCollectionDetails(
                    receivable.Id, null, locked.CustomerPartyId, account.Id, locked.SaleDate,
                    $"Malzeme satışı {locked.SaleNumber}", locked.CashAmount, Currencies.Try),
                collectionNumber,
                postedAtUtc);
            collection.Post(postedAtUtc);

            dbContext.CustomerCollections.Add(collection);
            dbContext.FinancialMovements.Add(
                FinancialMovement.ForPostedCollection(collection, receivable, postedAtUtc));
            collectionId = collection.Id;
        }

        locked.Post(costByLineId, receivable.Id, collectionId, postedAtUtc);

        await CommitAsync(transaction, "Bu malzeme satışı daha önce post edilmiş.", cancellationToken);
    }

    public async Task SaveReversalAsync(
        MaterialSale sale,
        DateTime reversedAtUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sale);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await StockValuationLock.AcquireSharedAsync(dbContext.Database, cancellationToken);

        var locked = await LockAndReloadSaleAsync(sale.Id, cancellationToken);
        if (locked.Status != SalesDocumentStatus.Posted)
        {
            throw Conflict("Bu malzeme satışı daha önce ters çevrilmiş veya henüz post edilmemiş.");
        }

        if (await dbContext.CustomerReturns.AsNoTracking().AnyAsync(
                item => item.MaterialSaleId == locked.Id && item.Status == SalesDocumentStatus.Posted,
                cancellationToken))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.ActiveCustomerReturn,
                "Post edilmiş müşteri iadeleri ters çevrilmeden satış ters çevrilemez.");
        }

        var receivable = await LockReceivableAsync(locked.CustomerReceivableId!.Value, cancellationToken);

        if (await dbContext.CustomerCollections.AsNoTracking().AnyAsync(
                collection => collection.CustomerReceivableId == receivable.Id
                              && collection.Status == CollectionStatus.Posted
                              && collection.Id != locked.CustomerCollectionId,
                cancellationToken))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.ActiveCustomerCollection,
                "Alacağa bağlı tahsilatlar ters çevrilmeden satış ters çevrilemez.");
        }

        if (locked.CustomerCollectionId is { } collectionId)
        {
            var collection = await LockCollectionAsync(collectionId, cancellationToken);
            collection.MarkReversed(reversedAtUtc);
            var reversalCollectionId = Guid.CreateVersion7();
            var reversalCollection = CustomerCollection.CreateReversal(
                reversalCollectionId, collection,
                CustomerCollection.GenerateCollectionNumber(reversedAtUtc, reversalCollectionId),
                reversedAtUtc);
            dbContext.CustomerCollections.Add(reversalCollection);
            dbContext.FinancialMovements.Add(
                FinancialMovement.ForReversedCollection(collection, reversalCollection, receivable, reversedAtUtc));
        }

        receivable.MarkReversed(reversedAtUtc);
        var reversalReceivableId = Guid.CreateVersion7();
        var reversalReceivable = CustomerReceivable.CreateReversal(
            reversalReceivableId, receivable,
            CustomerReceivable.GenerateReceivableNumber(reversedAtUtc, reversalReceivableId),
            reversedAtUtc);
        dbContext.CustomerReceivables.Add(reversalReceivable);
        dbContext.FinancialMovements.Add(
            FinancialMovement.ForReversedReceivable(receivable, reversalReceivable, reversedAtUtc));

        var originals = await dbContext.StockMovements.AsNoTracking()
            .Where(movement => movement.SourceType == StockMovementSourceType.MaterialSale
                               && movement.SourceDocumentId == locked.Id
                               && movement.ReversalOfStockMovementId == null)
            .OrderBy(movement => movement.SourceLineId)
            .ToListAsync(cancellationToken);
        if (originals.Count == 0)
        {
            throw Conflict("Malzeme satışına bağlı stok hareketi bulunamadı.");
        }

        var reversals = originals.Select(original => StockMovement.CreateReversal(
            Guid.CreateVersion7(),
            original,
            StockMovementSourceType.MaterialSale,
            locked.Id,
            original.Id,
            StockMovementSourceLeg.Primary,
            locked.SaleDate,
            reversedAtUtc)).ToArray();

        await stockMovements.PostAsync(reversals, cancellationToken: cancellationToken);

        locked.MarkReversed(reversedAtUtc);

        await CommitAsync(transaction, "Bu malzeme satışı daha önce ters çevrilmiş.", cancellationToken);
    }

    /// <summary>
    /// Takes the sale's row lock and returns the aggregate as it exists under that lock, for the
    /// same reason <c>SupplierReturnRepository.LockAndReloadReturnAsync</c> does.
    /// </summary>
    private async Task<MaterialSale> LockAndReloadSaleAsync(
        Guid saleId,
        CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "MaterialSales" WHERE "Id" = {saleId} FOR UPDATE""",
            cancellationToken);

        foreach (var entry in dbContext.ChangeTracker.Entries<MaterialSaleLine>()
                     .Where(entry => entry.Entity.MaterialSaleId == saleId).ToList())
        {
            entry.State = EntityState.Detached;
        }

        foreach (var entry in dbContext.ChangeTracker.Entries<MaterialSale>()
                     .Where(entry => entry.Entity.Id == saleId).ToList())
        {
            entry.State = EntityState.Detached;
        }

        return await dbContext.MaterialSales.Include(sale => sale.Lines)
            .FirstAsync(sale => sale.Id == saleId, cancellationToken);
    }

    private async Task LockCustomerAsync(Guid customerPartyId, CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "Parties" WHERE "Id" = {customerPartyId} FOR SHARE""",
            cancellationToken);
        var customer = await dbContext.Parties.AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == customerPartyId, cancellationToken);
        if (customer is null || !customer.IsAssignable)
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.ArchivedCustomer,
                "Arşivlenmiş müşteri için malzeme satışı oluşturulamaz.");
        }
    }

    private async Task LockProjectAsync(Guid projectId, CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "Projects" WHERE "Id" = {projectId} FOR SHARE""",
            cancellationToken);
        var project = await dbContext.Projects.AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == projectId, cancellationToken);
        if (project is null || project.IsArchived)
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.ArchivedProject,
                "Arşivlenmiş proje için malzeme satışı oluşturulamaz.");
        }
    }

    private async Task<FinancialAccount> LockFinancialAccountAsync(
        Guid financialAccountId, CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "FinancialAccounts" WHERE "Id" = {financialAccountId} FOR SHARE""",
            cancellationToken);
        var account = await dbContext.FinancialAccounts.AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == financialAccountId, cancellationToken);
        if (account is null || !account.IsAssignable)
        {
            throw Conflict("Seçilen kasa/banka hesabı bulunamadı veya arşivlenmiş.");
        }

        return account;
    }

    private async Task<CustomerReceivable> LockReceivableAsync(Guid receivableId, CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "CustomerReceivables" WHERE "Id" = {receivableId} FOR UPDATE""",
            cancellationToken);
        return await dbContext.CustomerReceivables.FirstAsync(
            item => item.Id == receivableId, cancellationToken);
    }

    private async Task<CustomerCollection> LockCollectionAsync(Guid collectionId, CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "CustomerCollections" WHERE "Id" = {collectionId} FOR UPDATE""",
            cancellationToken);
        return await dbContext.CustomerCollections.FirstAsync(
            item => item.Id == collectionId, cancellationToken);
    }

    private async Task<IReadOnlyCollection<StockMovement>> BuildOutboundMovementsAsync(
        MaterialSale sale,
        DateTime postedAtUtc,
        CancellationToken cancellationToken)
    {
        var productIds = sale.Lines.Select(line => line.ProductId).Distinct().Order().ToArray();
        var products = await dbContext.Products.Where(product => productIds.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, cancellationToken);
        var unitIds = sale.Lines.Select(line => line.UnitOfMeasureId).Distinct().Order().ToArray();
        var units = await dbContext.UnitsOfMeasure.Where(unit => unitIds.Contains(unit.Id))
            .ToDictionaryAsync(unit => unit.Id, cancellationToken);
        var warehouse = await dbContext.Warehouses.FirstOrDefaultAsync(
            item => item.Id == sale.WarehouseId, cancellationToken);
        if (warehouse is null)
        {
            throw new InventoryOperationException(OperationErrorKind.Validation,
                InventoryErrorCodes.ArchivedWarehouse, "Seçilen depo bulunamadı.");
        }

        return sale.Lines
            .OrderBy(line => line.ProductId).ThenBy(line => line.Id)
            .Select(line =>
            {
                if (!products.TryGetValue(line.ProductId, out var product)
                    || !units.TryGetValue(line.UnitOfMeasureId, out var unit))
                {
                    throw new InventoryOperationException(OperationErrorKind.Validation,
                        InventoryErrorCodes.ArchivedProduct,
                        "Satış satırındaki ürün veya ölçü birimi bulunamadı.");
                }

                return StockMovement.Create(
                    Guid.CreateVersion7(), product, unit, warehouse, line.Quantity,
                    StockMovementDirection.Out, StockMovementKind.Sale,
                    StockMovementSourceType.MaterialSale, sale.Id, line.Id,
                    StockMovementSourceLeg.Primary, sale.SaleDate, postedAtUtc);
            })
            .ToArray();
    }

    private static Dictionary<Guid, (decimal UnitCost, decimal LineCost)> BuildCostByLine(
        MaterialSale sale,
        IReadOnlyCollection<StockMovement> outbound,
        IReadOnlyList<StockCostEntry> costEntries)
    {
        var entryByMovementId = costEntries.ToDictionary(entry => entry.StockMovementId!.Value);
        var movementByLineId = outbound.ToDictionary(movement => movement.SourceLineId);

        var result = new Dictionary<Guid, (decimal, decimal)>();
        foreach (var line in sale.Lines)
        {
            var movement = movementByLineId[line.Id];
            var entry = entryByMovementId[movement.Id];
            var lineCost = Math.Abs(entry.SignedCostValue);
            var unitCost = decimal.Round(
                lineCost / line.Quantity, GoodsReceipt.UnitPriceScale, MidpointRounding.AwayFromZero);
            result[line.Id] = (unitCost, lineCost);
        }

        return result;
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

    private IQueryable<MaterialSaleLine> DraftLines() =>
        dbContext.MaterialSales.AsNoTracking()
            .Where(sale => sale.Status == SalesDocumentStatus.Draft)
            .SelectMany(sale => sale.Lines);

    private static IQueryable<MaterialSale> Filter(
        IQueryable<MaterialSale> query,
        MaterialSaleSearchCriteria criteria)
    {
        if (criteria.Status is { } status) query = query.Where(item => item.Status == status);
        if (criteria.CustomerPartyId is { } customer) query = query.Where(item => item.CustomerPartyId == customer);
        if (criteria.ProjectId is { } project) query = query.Where(item => item.ProjectId == project);
        if (criteria.WarehouseId is { } warehouse) query = query.Where(item => item.WarehouseId == warehouse);
        if (criteria.FromDate is { } from) query = query.Where(item => item.SaleDate >= from);
        if (criteria.ToDate is { } to) query = query.Where(item => item.SaleDate <= to);
        return query;
    }

    // Split query for the same reason ProjectMaterialIssueRepository.ToResponses uses it: the
    // correlated PostedReturnQuantity Sum() inside the Lines projection cannot be inlined alongside
    // the other per-line scalar subqueries without Npgsql raising NpgsqlOperationInProgressException
    // on the still-open outer reader.
    private IQueryable<MaterialSaleResponse> ToResponses(IQueryable<MaterialSale> query) =>
        query.AsSplitQuery().Select(sale => new MaterialSaleResponse(
            sale.Id, sale.SaleNumber, sale.CustomerPartyId,
            dbContext.Parties.Where(party => party.Id == sale.CustomerPartyId)
                .Select(party => party.DisplayName).First(),
            sale.ProjectId,
            sale.ProjectId == null ? null : dbContext.Projects
                .Where(project => project.Id == sale.ProjectId).Select(project => project.Code).First(),
            sale.ProjectId == null ? null : dbContext.Projects
                .Where(project => project.Id == sale.ProjectId).Select(project => project.Name).First(),
            sale.WarehouseId,
            dbContext.Warehouses.Where(warehouse => warehouse.Id == sale.WarehouseId)
                .Select(warehouse => warehouse.Code).First(),
            dbContext.Warehouses.Where(warehouse => warehouse.Id == sale.WarehouseId)
                .Select(warehouse => warehouse.Name).First(),
            sale.SaleDate, sale.ExternalReference, sale.Note, sale.Status,
            sale.Lines.Sum(line => Math.Round(line.Quantity * line.UnitPrice, 2)),
            sale.CashAmount,
            sale.Lines.Sum(line => Math.Round(line.Quantity * line.UnitPrice, 2)) - sale.CashAmount,
            sale.FinancialAccountId,
            sale.FinancialAccountId == null ? null : dbContext.FinancialAccounts
                .Where(account => account.Id == sale.FinancialAccountId).Select(account => account.Name).First(),
            sale.Lines.Sum(line => line.LineCost ?? 0m),
            sale.CustomerReceivableId, sale.CustomerCollectionId,
            sale.CreatedAtUtc, sale.UpdatedAtUtc, sale.PostedAtUtc, sale.ReversedAtUtc,
            sale.Lines.OrderBy(line => line.Id).Select(line => new MaterialSaleLineResponse(
                line.Id, line.ProductId,
                dbContext.Products.Where(product => product.Id == line.ProductId)
                    .Select(product => product.Code).First(),
                dbContext.Products.Where(product => product.Id == line.ProductId)
                    .Select(product => product.Name).First(),
                line.UnitOfMeasureId,
                dbContext.UnitsOfMeasure.Where(unit => unit.Id == line.UnitOfMeasureId)
                    .Select(unit => unit.Code).First(),
                dbContext.UnitsOfMeasure.Where(unit => unit.Id == line.UnitOfMeasureId)
                    .Select(unit => unit.QuantityScale).First(),
                line.Quantity, line.UnitPrice,
                Math.Round(line.Quantity * line.UnitPrice, 2),
                line.UnitCost, line.LineCost,
                PostedReturnQuantity(dbContext, line.Id),
                line.Quantity - PostedReturnQuantity(dbContext, line.Id) < 0m
                    ? 0m
                    : line.Quantity - PostedReturnQuantity(dbContext, line.Id))).ToList()));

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
