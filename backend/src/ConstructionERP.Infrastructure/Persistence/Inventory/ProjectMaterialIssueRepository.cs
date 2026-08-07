using ConstructionERP.Application.Common;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace ConstructionERP.Infrastructure.Persistence.Inventory;

/// <summary>
/// EF Core persistence for project material issues.
/// </summary>
/// <remarks>
/// <para>
/// Posting takes locks in the ADR-011 INV-06 section 10 order: the global valuation lock shared,
/// the issue row, the project row, then the existing ADR-011 stock master and
/// <c>(product, warehouse)</c> advisory locks taken by <see cref="IStockMovementRepository.PostAsync"/>.
/// </para>
/// <para>
/// Cost is never supplied by this repository: an outbound movement with no cost intent consumes
/// the pair's moving weighted average inside <see cref="IStockMovementRepository.PostAsync"/>,
/// which already implements the ADR-011 section 6.2 residual rule (the line that empties a pair
/// takes the whole remaining value). This repository only reads back what was actually charged
/// and freezes it on the posted line.
/// </para>
/// </remarks>
internal sealed class ProjectMaterialIssueRepository(
    ConstructionErpDbContext dbContext,
    IStockMovementRepository stockMovements) : IProjectMaterialIssueRepository
{
    public async Task<PagedResult<ProjectMaterialIssueResponse>> SearchAsync(
        ProjectMaterialIssueSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = Filter(dbContext.ProjectMaterialIssues.AsNoTracking(), criteria);
        var totalCount = await query.CountAsync(cancellationToken);
        var items = await ToResponses(query
                .OrderByDescending(item => item.IssueDate)
                .ThenByDescending(item => item.CreatedAtUtc))
            .Skip(criteria.Pagination.Skip)
            .Take(criteria.Pagination.PageSize)
            .ToListAsync(cancellationToken);
        return new(items, criteria.Pagination.Page, criteria.Pagination.PageSize, totalCount);
    }

    public Task<ProjectMaterialIssueResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        ToResponses(dbContext.ProjectMaterialIssues.AsNoTracking().Where(item => item.Id == id))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<ProjectMaterialIssue?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        dbContext.ProjectMaterialIssues
            .Include(issue => issue.Lines)
            .FirstOrDefaultAsync(issue => issue.Id == id, cancellationToken);

    public Task<bool> IssueNumberExistsAsync(
        string issueNumber,
        CancellationToken cancellationToken = default) =>
        dbContext.ProjectMaterialIssues.AnyAsync(
            issue => issue.IssueNumber == issueNumber, cancellationToken);

    public Task<bool> HasOpenDraftForProjectAsync(
        Guid projectId,
        CancellationToken cancellationToken = default) =>
        dbContext.ProjectMaterialIssues.AsNoTracking().AnyAsync(
            issue => issue.Status == ProjectMaterialDocumentStatus.Draft
                     && issue.ProjectId == projectId,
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
        dbContext.ProjectMaterialIssues.AsNoTracking().AnyAsync(
            issue => issue.Status == ProjectMaterialDocumentStatus.Draft
                     && issue.WarehouseId == warehouseId,
            cancellationToken);

    public void Add(ProjectMaterialIssue issue) => dbContext.ProjectMaterialIssues.Add(issue);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);

    public async Task SaveUpdateAsync(
        ProjectMaterialIssue issue,
        ProjectMaterialIssueDetails details,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(issue);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var locked = await LockAndReloadIssueAsync(issue.Id, cancellationToken);
        if (locked.Status != ProjectMaterialDocumentStatus.Draft)
        {
            throw Conflict("Yalnızca taslak proje malzeme çıkışı değiştirilebilir.");
        }

        locked.Update(details, utcNow);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task SavePostAsync(
        ProjectMaterialIssue issue,
        DateTime postedAtUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(issue);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await StockValuationLock.AcquireSharedAsync(dbContext.Database, cancellationToken);

        var locked = await LockAndReloadIssueAsync(issue.Id, cancellationToken);
        if (locked.Status != ProjectMaterialDocumentStatus.Draft)
        {
            throw Conflict("Yalnızca taslak proje malzeme çıkışı post edilebilir.");
        }

        // The valuation gate is explicit and total: an unvalued issue must never post at all, not
        // even at zero cost (ADR-011 INV-06 section 3.4). Checked under the shared lock just
        // acquired, so it is consistent with whatever the cutover state actually is.
        if (!await dbContext.StockValuationOpenings.AsNoTracking().AnyAsync(
                opening => opening.Status == StockDocumentStatus.Posted, cancellationToken))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.ValuationNotActivated,
                "Stok değerleme başlatılmadı. Önce açılış değerlemesi post edilmelidir.");
        }

        await LockProjectAsync(locked.ProjectId, cancellationToken);

        var outbound = await BuildOutboundMovementsAsync(locked, postedAtUtc, cancellationToken);
        var costEntries = await stockMovements.PostAsync(outbound, cancellationToken: cancellationToken);

        var costByLineId = BuildCostByLine(locked, outbound, costEntries);
        locked.Post(costByLineId, postedAtUtc);

        dbContext.FinancialMovements.Add(FinancialMovement.ForProjectMaterialIssueCost(
            locked.Id, locked.ProjectId, locked.IssueNumber, locked.TotalCost,
            locked.IssueDate, postedAtUtc));

        await CommitAsync(
            transaction, "Bu proje malzeme çıkışı daha önce post edilmiş.", cancellationToken);
    }

    public async Task SaveReversalAsync(
        ProjectMaterialIssue issue,
        DateTime reversedAtUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(issue);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await StockValuationLock.AcquireSharedAsync(dbContext.Database, cancellationToken);

        var locked = await LockAndReloadIssueAsync(issue.Id, cancellationToken);
        if (locked.Status != ProjectMaterialDocumentStatus.Posted)
        {
            throw Conflict(
                "Bu proje malzeme çıkışı daha önce ters çevrilmiş veya henüz post edilmemiş.");
        }

        if (await dbContext.ProjectMaterialReturns.AsNoTracking().AnyAsync(
                item => item.ProjectMaterialIssueId == locked.Id
                        && item.Status == ProjectMaterialDocumentStatus.Posted,
                cancellationToken))
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.ActiveProjectReturn,
                "Post edilmiş proje malzeme iadeleri ters çevrilmeden çıkış ters çevrilemez.");
        }

        var originals = await dbContext.StockMovements.AsNoTracking()
            .Where(movement => movement.SourceType == StockMovementSourceType.ProjectIssue
                               && movement.SourceDocumentId == locked.Id
                               && movement.ReversalOfStockMovementId == null)
            .OrderBy(movement => movement.SourceLineId)
            .ToListAsync(cancellationToken);
        if (originals.Count == 0)
        {
            throw Conflict("Proje malzeme çıkışına bağlı stok hareketi bulunamadı.");
        }

        var reversals = originals.Select(original => StockMovement.CreateReversal(
            Guid.CreateVersion7(),
            original,
            StockMovementSourceType.ProjectIssue,
            locked.Id,
            original.Id,
            StockMovementSourceLeg.Primary,
            locked.IssueDate,
            reversedAtUtc)).ToArray();

        // No intents: the counter cost entries put back exactly what each original entry took
        // out, read from the persisted rows.
        await stockMovements.PostAsync(reversals, cancellationToken: cancellationToken);

        dbContext.FinancialMovements.Add(FinancialMovement.ForReversedProjectMaterialIssueCost(
            locked.Id, locked.ProjectId, locked.IssueNumber, locked.TotalCost,
            locked.IssueDate, reversedAtUtc));
        locked.MarkReversed(reversedAtUtc);

        await CommitAsync(
            transaction, "Bu proje malzeme çıkışı daha önce ters çevrilmiş.", cancellationToken);
    }

    /// <summary>
    /// Takes the issue's row lock and returns the aggregate as it exists under that lock, for the
    /// same reason <c>SupplierReturnRepository.LockAndReloadReturnAsync</c> does.
    /// </summary>
    private async Task<ProjectMaterialIssue> LockAndReloadIssueAsync(
        Guid issueId,
        CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "ProjectMaterialIssues" WHERE "Id" = {issueId} FOR UPDATE""",
            cancellationToken);

        foreach (var entry in dbContext.ChangeTracker.Entries<ProjectMaterialIssueLine>()
                     .Where(entry => entry.Entity.ProjectMaterialIssueId == issueId).ToList())
        {
            entry.State = EntityState.Detached;
        }

        foreach (var entry in dbContext.ChangeTracker.Entries<ProjectMaterialIssue>()
                     .Where(entry => entry.Entity.Id == issueId).ToList())
        {
            entry.State = EntityState.Detached;
        }

        return await dbContext.ProjectMaterialIssues.Include(item => item.Lines)
            .FirstAsync(item => item.Id == issueId, cancellationToken);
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
                "Arşivlenmiş proje için malzeme çıkışı oluşturulamaz.");
        }
    }

    private async Task<IReadOnlyCollection<StockMovement>> BuildOutboundMovementsAsync(
        ProjectMaterialIssue issue,
        DateTime postedAtUtc,
        CancellationToken cancellationToken)
    {
        var productIds = issue.Lines.Select(line => line.ProductId).Distinct().Order().ToArray();
        var products = await dbContext.Products.Where(product => productIds.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, cancellationToken);
        var unitIds = issue.Lines.Select(line => line.UnitOfMeasureId).Distinct().Order().ToArray();
        var units = await dbContext.UnitsOfMeasure.Where(unit => unitIds.Contains(unit.Id))
            .ToDictionaryAsync(unit => unit.Id, cancellationToken);
        var warehouse = await dbContext.Warehouses.FirstOrDefaultAsync(
            item => item.Id == issue.WarehouseId, cancellationToken);
        if (warehouse is null)
        {
            throw new InventoryOperationException(OperationErrorKind.Validation,
                InventoryErrorCodes.ArchivedWarehouse, "Seçilen depo bulunamadı.");
        }

        return issue.Lines
            .OrderBy(line => line.ProductId).ThenBy(line => line.Id)
            .Select(line =>
            {
                if (!products.TryGetValue(line.ProductId, out var product)
                    || !units.TryGetValue(line.UnitOfMeasureId, out var unit))
                {
                    throw new InventoryOperationException(OperationErrorKind.Validation,
                        InventoryErrorCodes.ArchivedProduct,
                        "Çıkış satırındaki ürün veya ölçü birimi bulunamadı.");
                }

                return StockMovement.Create(
                    Guid.CreateVersion7(), product, unit, warehouse, line.Quantity,
                    StockMovementDirection.Out, StockMovementKind.ProjectIssue,
                    StockMovementSourceType.ProjectIssue, issue.Id, line.Id,
                    StockMovementSourceLeg.Primary, issue.IssueDate, postedAtUtc);
            })
            .ToArray();
    }

    /// <summary>
    /// Reads back what the value ledger actually charged each outbound movement and maps it to
    /// the issue line it accompanies, so the domain can freeze it.
    /// </summary>
    private static Dictionary<Guid, (decimal UnitCost, decimal LineCost)> BuildCostByLine(
        ProjectMaterialIssue issue,
        IReadOnlyCollection<StockMovement> outbound,
        IReadOnlyList<StockCostEntry> costEntries)
    {
        var entryByMovementId = costEntries.ToDictionary(entry => entry.StockMovementId!.Value);
        var movementByLineId = outbound.ToDictionary(movement => movement.SourceLineId);

        var result = new Dictionary<Guid, (decimal, decimal)>();
        foreach (var line in issue.Lines)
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

    private IQueryable<ProjectMaterialIssueLine> DraftLines() =>
        dbContext.ProjectMaterialIssues.AsNoTracking()
            .Where(issue => issue.Status == ProjectMaterialDocumentStatus.Draft)
            .SelectMany(issue => issue.Lines);

    private static IQueryable<ProjectMaterialIssue> Filter(
        IQueryable<ProjectMaterialIssue> query,
        ProjectMaterialIssueSearchCriteria criteria)
    {
        if (criteria.Status is { } status) query = query.Where(item => item.Status == status);
        if (criteria.ProjectId is { } project) query = query.Where(item => item.ProjectId == project);
        if (criteria.WarehouseId is { } warehouse) query = query.Where(item => item.WarehouseId == warehouse);
        if (criteria.FromDate is { } from) query = query.Where(item => item.IssueDate >= from);
        if (criteria.ToDate is { } to) query = query.Where(item => item.IssueDate <= to);
        return query;
    }

    // Split query for the same reason GoodsReceiptRepository/SupplierReturnRepository use it:
    // the correlated PostedReturnQuantity Sum() inside the Lines projection cannot be inlined
    // alongside the other per-line scalar subqueries without Npgsql raising
    // NpgsqlOperationInProgressException on the still-open outer reader.
    private IQueryable<ProjectMaterialIssueResponse> ToResponses(
        IQueryable<ProjectMaterialIssue> query) =>
        query.AsSplitQuery().Select(issue => new ProjectMaterialIssueResponse(
            issue.Id, issue.IssueNumber, issue.ProjectId,
            dbContext.Projects.Where(project => project.Id == issue.ProjectId)
                .Select(project => project.Code).First(),
            dbContext.Projects.Where(project => project.Id == issue.ProjectId)
                .Select(project => project.Name).First(),
            issue.WarehouseId,
            dbContext.Warehouses.Where(warehouse => warehouse.Id == issue.WarehouseId)
                .Select(warehouse => warehouse.Code).First(),
            dbContext.Warehouses.Where(warehouse => warehouse.Id == issue.WarehouseId)
                .Select(warehouse => warehouse.Name).First(),
            issue.IssueDate, issue.Note, issue.Status,
            issue.Lines.Sum(line => line.LineCost ?? 0m),
            issue.CreatedAtUtc, issue.UpdatedAtUtc, issue.PostedAtUtc, issue.ReversedAtUtc,
            issue.Lines.OrderBy(line => line.Id).Select(line => new ProjectMaterialIssueLineResponse(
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
                line.Quantity, line.UnitCost, line.LineCost,
                PostedReturnQuantity(dbContext, line.Id),
                line.Quantity - PostedReturnQuantity(dbContext, line.Id) < 0m
                    ? 0m
                    : line.Quantity - PostedReturnQuantity(dbContext, line.Id))).ToList()));

    /// <summary>
    /// Cumulative quantity posted, non-reversed <c>ProjectMaterialReturn</c> lines have returned
    /// against one issue line. Static and takes <paramref name="dbContext"/> as a parameter for
    /// the same EF Core translation reason <c>SupplierReturnRepository.PostedReturnQuantity</c>
    /// does.
    /// </summary>
    private static decimal PostedReturnQuantity(
        ConstructionErpDbContext dbContext,
        Guid projectMaterialIssueLineId) =>
        dbContext.ProjectMaterialReturns
            .Where(item => item.Status == ProjectMaterialDocumentStatus.Posted)
            .SelectMany(item => item.Lines)
            .Where(returnLine => returnLine.ProjectMaterialIssueLineId == projectMaterialIssueLineId)
            .Sum(returnLine => (decimal?)returnLine.Quantity) ?? 0m;

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    private static InventoryOperationException Conflict(string message) =>
        new(OperationErrorKind.Conflict, InventoryErrorCodes.InvalidLifecycle, message);
}
