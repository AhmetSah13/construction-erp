using ConstructionERP.Application.Common;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ConstructionERP.Infrastructure.Persistence.Inventory;

internal sealed class StockDocumentRepository(
    ConstructionErpDbContext dbContext,
    IStockMovementRepository stockMovements) : IStockDocumentRepository
{
    public async Task<PagedResult<StockDocumentResponse>> SearchAsync(
        StockDocumentSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = dbContext.StockDocuments.AsNoTracking()
            .Where(document => document.Type == criteria.Type);

        if (criteria.Status is { } status)
        {
            query = query.Where(document => document.Status == status);
        }

        if (criteria.FromDate is { } fromDate)
        {
            query = query.Where(document => document.DocumentDate >= fromDate);
        }

        if (criteria.ToDate is { } toDate)
        {
            query = query.Where(document => document.DocumentDate <= toDate);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await ToResponses(query
                .OrderByDescending(document => document.DocumentDate)
                .ThenByDescending(document => document.CreatedAtUtc))
            .Skip(criteria.Pagination.Skip)
            .Take(criteria.Pagination.PageSize)
            .ToListAsync(cancellationToken);

        return new(items, criteria.Pagination.Page, criteria.Pagination.PageSize, totalCount);
    }

    public async Task<StockDocumentResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        await ToResponses(dbContext.StockDocuments.AsNoTracking()
                .Where(document => document.Id == id))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<StockDocument?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        await dbContext.StockDocuments
            .Include(document => document.Lines)
            .FirstOrDefaultAsync(document => document.Id == id, cancellationToken);

    public Task<bool> DocumentNumberExistsAsync(
        string documentNumber,
        CancellationToken cancellationToken = default) =>
        dbContext.StockDocuments.AnyAsync(
            document => document.DocumentNumber == documentNumber,
            cancellationToken);

    public Task<bool> HasOpenDraftForProductAsync(
        Guid productId,
        CancellationToken cancellationToken = default) =>
        dbContext.StockDocuments.AsNoTracking()
            .Where(document => document.Status == StockDocumentStatus.Draft)
            .SelectMany(document => document.Lines)
            .AnyAsync(line => line.ProductId == productId, cancellationToken);

    public Task<bool> HasOpenDraftForWarehouseAsync(
        Guid warehouseId,
        CancellationToken cancellationToken = default) =>
        dbContext.StockDocuments.AsNoTracking()
            .Where(document => document.Status == StockDocumentStatus.Draft)
            .SelectMany(document => document.Lines)
            .AnyAsync(line => line.WarehouseId == warehouseId, cancellationToken);

    public async Task<IReadOnlyList<StockMovement>> GetMovementsForDocumentAsync(
        Guid documentId,
        CancellationToken cancellationToken = default) =>
        await dbContext.StockMovements.AsNoTracking()
            .Where(movement => movement.SourceDocumentId == documentId
                               && movement.ReversalOfStockMovementId == null)
            .OrderBy(movement => movement.SourceLineId)
            .ToListAsync(cancellationToken);

    public void Add(StockDocument document) => dbContext.StockDocuments.Add(document);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);

    public async Task SavePostAsync(
        StockDocument document,
        IReadOnlyCollection<StockMovement> movements,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(movements);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await StockValuationLock.AcquireSharedAsync(dbContext.Database, cancellationToken);
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "StockDocuments" WHERE "Id" = {document.Id} FOR UPDATE""",
            cancellationToken);
        await dbContext.Entry(document).ReloadAsync(cancellationToken);
        await dbContext.Entry(document).Collection(item => item.Lines).LoadAsync(cancellationToken);

        if (document.Status != StockDocumentStatus.Draft)
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.InvalidLifecycle,
                "Yalnızca taslak stok belgesi post edilebilir.");
        }

        document.Post(movements.First().PostedAtUtc);
        await stockMovements.PostAsync(movements, CostIntentsOf(document, movements), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// What each posted line is worth, read from the document under its row lock.
    /// </summary>
    /// <remarks>
    /// Inbound lines carry their own <c>UnitCost</c>; a line without one simply supplies no intent,
    /// and the value ledger decides what that means — nothing while the system is unvalued, and
    /// <c>inventory.missing_unit_cost</c> once it is. Outbound lines never carry a cost: they
    /// consume the pair's moving average.
    /// </remarks>
    private static Dictionary<Guid, StockCostIntent> CostIntentsOf(
        StockDocument document,
        IEnumerable<StockMovement> movements)
    {
        var unitCostByLineId = document.Lines
            .Where(line => line.UnitCost is not null)
            .ToDictionary(line => line.Id, line => line.UnitCost!.Value);

        return movements
            .Where(movement => unitCostByLineId.ContainsKey(movement.SourceLineId))
            .ToDictionary(
                movement => movement.Id,
                movement => StockCostIntent.Explicit(StockCostEntry.RoundValue(
                    Math.Abs(movement.SignedQuantity) * unitCostByLineId[movement.SourceLineId])));
    }

    public async Task SaveReversalAsync(
        StockDocument document,
        IReadOnlyCollection<StockMovement> reversalMovements,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(reversalMovements);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await StockValuationLock.AcquireSharedAsync(dbContext.Database, cancellationToken);
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "StockDocuments" WHERE "Id" = {document.Id} FOR UPDATE""",
            cancellationToken);
        await dbContext.Entry(document).ReloadAsync(cancellationToken);

        if (document.Status != StockDocumentStatus.Posted)
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.InvalidLifecycle,
                "Yalnızca post edilmiş stok belgesi ters çevrilebilir.");
        }

        document.MarkReversed(reversalMovements.First().PostedAtUtc);
        try
        {
            // No intents: a reversal's value is the persisted value of the entry it cancels.
            await stockMovements.PostAsync(reversalMovements, cancellationToken: cancellationToken);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
            })
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.InvalidLifecycle,
                "Bu stok belgesi daha önce ters çevrilmiş.");
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private IQueryable<StockDocumentResponse> ToResponses(IQueryable<StockDocument> query) =>
        query.Select(document => new StockDocumentResponse(
            document.Id,
            document.DocumentNumber,
            document.Type,
            document.DocumentDate,
            document.ReasonCode,
            document.Note,
            document.Status,
            document.CreatedAtUtc,
            document.UpdatedAtUtc,
            document.PostedAtUtc,
            document.ReversedAtUtc,
            document.Lines
                .OrderBy(line => line.Id)
                .Select(line => new StockDocumentLineResponse(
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
                            .Select(product => product.BaseUnitOfMeasureId)
                            .First())
                        .Select(unit => unit.Code)
                        .First(),
                    dbContext.UnitsOfMeasure
                        .Where(unit => unit.Id == dbContext.Products
                            .Where(product => product.Id == line.ProductId)
                            .Select(product => product.BaseUnitOfMeasureId)
                            .First())
                        .Select(unit => unit.QuantityScale)
                        .First(),
                    line.WarehouseId,
                    dbContext.Warehouses.Where(warehouse => warehouse.Id == line.WarehouseId)
                        .Select(warehouse => warehouse.Code).First(),
                    dbContext.Warehouses.Where(warehouse => warehouse.Id == line.WarehouseId)
                        .Select(warehouse => warehouse.Name).First(),
                    line.Quantity,
                    line.Direction,
                    line.UnitCost))
                .ToList()));
}
