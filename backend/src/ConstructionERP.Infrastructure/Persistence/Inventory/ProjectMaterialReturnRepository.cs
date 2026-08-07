using ConstructionERP.Application.Common;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace ConstructionERP.Infrastructure.Persistence.Inventory;

/// <summary>
/// EF Core persistence for project material returns.
/// </summary>
/// <remarks>
/// <para>
/// Posting locks the return row, the source issue, the referenced issue lines by ascending
/// identifier, then the project, and finally the ADR-011 stock master and pair advisory locks
/// (ADR-011 INV-06 section 10). Project material issue posting/reversal take the document-then-
/// issue-then-lines-then-project-then-stock order too, so the two paths serialize instead of
/// deadlocking.
/// </para>
/// <para>
/// Returned material re-enters stock at the frozen issue-line cost, not the pair's current
/// average (ADR-011 INV-06 section 7, section 9.1): each inbound movement carries an explicit
/// cost intent equal to the amount the residual allocation below decided.
/// </para>
/// </remarks>
internal sealed class ProjectMaterialReturnRepository(
    ConstructionErpDbContext dbContext,
    IStockMovementRepository stockMovements) : IProjectMaterialReturnRepository
{
    public async Task<PagedResult<ProjectMaterialReturnResponse>> SearchAsync(
        ProjectMaterialReturnSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = Filter(dbContext.ProjectMaterialReturns.AsNoTracking(), criteria);
        var totalCount = await query.CountAsync(cancellationToken);
        var items = await ToResponses(query
                .OrderByDescending(item => item.ReturnDate)
                .ThenByDescending(item => item.CreatedAtUtc))
            .Skip(criteria.Pagination.Skip)
            .Take(criteria.Pagination.PageSize)
            .ToListAsync(cancellationToken);
        return new(items, criteria.Pagination.Page, criteria.Pagination.PageSize, totalCount);
    }

    public Task<ProjectMaterialReturnResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        ToResponses(dbContext.ProjectMaterialReturns.AsNoTracking().Where(item => item.Id == id))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<ProjectMaterialReturn?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        dbContext.ProjectMaterialReturns
            .Include(item => item.Lines)
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

    public Task<bool> ReturnNumberExistsAsync(
        string returnNumber,
        CancellationToken cancellationToken = default) =>
        dbContext.ProjectMaterialReturns.AnyAsync(
            item => item.ReturnNumber == returnNumber, cancellationToken);

    public async Task<decimal> SumPostedQuantityForIssueLineAsync(
        Guid projectMaterialIssueLineId,
        Guid? excludingReturnId = null,
        CancellationToken cancellationToken = default) =>
        await PostedReturnLines(excludingReturnId)
            .Where(line => line.ProjectMaterialIssueLineId == projectMaterialIssueLineId)
            .SumAsync(line => line.Quantity, cancellationToken);

    public Task<bool> HasActivePostedReturnForIssueAsync(
        Guid projectMaterialIssueId,
        CancellationToken cancellationToken = default) =>
        dbContext.ProjectMaterialReturns.AsNoTracking().AnyAsync(
            item => item.ProjectMaterialIssueId == projectMaterialIssueId
                    && item.Status == ProjectMaterialDocumentStatus.Posted,
            cancellationToken);

    public Task<bool> HasOpenDraftForProjectAsync(
        Guid projectId,
        CancellationToken cancellationToken = default) =>
        dbContext.ProjectMaterialReturns.AsNoTracking().AnyAsync(
            item => item.Status == ProjectMaterialDocumentStatus.Draft
                    && item.ProjectId == projectId,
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
        dbContext.ProjectMaterialReturns.AsNoTracking().AnyAsync(
            item => item.Status == ProjectMaterialDocumentStatus.Draft
                    && item.WarehouseId == warehouseId,
            cancellationToken);

    public void Add(ProjectMaterialReturn projectReturn) =>
        dbContext.ProjectMaterialReturns.Add(projectReturn);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);

    public async Task SaveUpdateAsync(
        ProjectMaterialReturn projectReturn,
        ProjectMaterialIssue sourceIssue,
        ProjectMaterialReturnDetails details,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(projectReturn);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var locked = await LockAndReloadReturnAsync(projectReturn.Id, cancellationToken);
        if (locked.Status != ProjectMaterialDocumentStatus.Draft)
        {
            throw Conflict("Yalnızca taslak proje malzeme iadesi değiştirilebilir.");
        }

        locked.Update(sourceIssue, details, utcNow);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task SavePostAsync(
        ProjectMaterialReturn projectReturn,
        DateTime postedAtUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(projectReturn);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await StockValuationLock.AcquireSharedAsync(dbContext.Database, cancellationToken);
        var locked = await LockAndReloadReturnAsync(projectReturn.Id, cancellationToken);
        if (locked.Status != ProjectMaterialDocumentStatus.Draft)
        {
            throw Conflict("Yalnızca taslak proje malzeme iadesi post edilebilir.");
        }

        var issue = await LockIssueAsync(locked, cancellationToken);
        if (issue.Status != ProjectMaterialDocumentStatus.Posted)
        {
            throw new InventoryOperationException(
                OperationErrorKind.Conflict,
                InventoryErrorCodes.SourceIssueNotPosted,
                "Proje malzeme iadesi yalnızca post edilmiş bir çıkışa yapılabilir.");
        }

        await LockIssueLinesAsync(locked, cancellationToken);
        await EnsureRemainingReturnableAsync(locked, issue, cancellationToken);
        await LockProjectAsync(locked.ProjectId, cancellationToken);

        // Decided under the issue-line locks taken above, so concurrent returns against the same
        // line cannot both read the same uncredited residual.
        var allocations = await AllocateCreditsAsync(locked, issue, cancellationToken);

        var inbound = await BuildInboundMovementsAsync(locked, issue, postedAtUtc, cancellationToken);
        await stockMovements.PostAsync(
            inbound,
            inbound.ToDictionary(
                movement => movement.Id,
                movement => StockCostIntent.Explicit(allocations[movement.SourceLineId])),
            cancellationToken);

        var total = allocations.Values.Sum();
        dbContext.FinancialMovements.Add(FinancialMovement.ForProjectMaterialReturnCredit(
            locked.Id, locked.ProjectId, locked.ReturnNumber, total, locked.ReturnDate, postedAtUtc));
        locked.Post(allocations, postedAtUtc);

        await CommitAsync(
            transaction, "Bu proje malzeme iadesi daha önce post edilmiş.", cancellationToken);
    }

    public async Task SaveReversalAsync(
        ProjectMaterialReturn projectReturn,
        DateTime reversedAtUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(projectReturn);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await StockValuationLock.AcquireSharedAsync(dbContext.Database, cancellationToken);
        var locked = await LockAndReloadReturnAsync(projectReturn.Id, cancellationToken);
        if (locked.Status != ProjectMaterialDocumentStatus.Posted)
        {
            throw Conflict(
                "Bu proje malzeme iadesi daha önce ters çevrilmiş veya henüz post edilmemiş.");
        }

        if (!locked.IsFullyCredited)
        {
            throw Conflict("Proje malzeme iadesinin post edilmiş kredi tutarı bulunamadı.");
        }

        var originals = await dbContext.StockMovements.AsNoTracking()
            .Where(movement => movement.SourceType == StockMovementSourceType.ProjectReturn
                               && movement.SourceDocumentId == locked.Id
                               && movement.ReversalOfStockMovementId == null)
            .OrderBy(movement => movement.SourceLineId)
            .ToListAsync(cancellationToken);
        if (originals.Count == 0)
        {
            throw Conflict("Proje malzeme iadesine bağlı stok hareketi bulunamadı.");
        }

        var reversals = originals.Select(original => StockMovement.CreateReversal(
            Guid.CreateVersion7(),
            original,
            StockMovementSourceType.ProjectReturn,
            locked.Id,
            original.Id,
            StockMovementSourceLeg.Primary,
            locked.ReturnDate,
            reversedAtUtc)).ToArray();

        await stockMovements.PostAsync(reversals, cancellationToken: cancellationToken);

        dbContext.FinancialMovements.Add(FinancialMovement.ForReversedProjectMaterialReturnCredit(
            locked.Id, locked.ProjectId, locked.ReturnNumber, locked.CreditedTotal,
            locked.ReturnDate, reversedAtUtc));
        locked.MarkReversed(reversedAtUtc);

        await CommitAsync(
            transaction, "Bu proje malzeme iadesi daha önce ters çevrilmiş.", cancellationToken);
    }

    private async Task<ProjectMaterialReturn> LockAndReloadReturnAsync(
        Guid projectMaterialReturnId,
        CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "ProjectMaterialReturns" WHERE "Id" = {projectMaterialReturnId} FOR UPDATE""",
            cancellationToken);

        foreach (var entry in dbContext.ChangeTracker.Entries<ProjectMaterialReturnLine>()
                     .Where(entry => entry.Entity.ProjectMaterialReturnId == projectMaterialReturnId)
                     .ToList())
        {
            entry.State = EntityState.Detached;
        }

        foreach (var entry in dbContext.ChangeTracker.Entries<ProjectMaterialReturn>()
                     .Where(entry => entry.Entity.Id == projectMaterialReturnId).ToList())
        {
            entry.State = EntityState.Detached;
        }

        return await dbContext.ProjectMaterialReturns.Include(item => item.Lines)
            .FirstAsync(item => item.Id == projectMaterialReturnId, cancellationToken);
    }

    private async Task<ProjectMaterialIssue> LockIssueAsync(
        ProjectMaterialReturn projectReturn,
        CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "ProjectMaterialIssues" WHERE "Id" = {projectReturn.ProjectMaterialIssueId} FOR UPDATE""",
            cancellationToken);
        var issue = await dbContext.ProjectMaterialIssues.Include(item => item.Lines)
            .FirstOrDefaultAsync(
                item => item.Id == projectReturn.ProjectMaterialIssueId, cancellationToken)
            ?? throw Conflict("Proje malzeme iadesinin kaynak çıkışı bulunamadı.");
        await dbContext.Entry(issue).ReloadAsync(cancellationToken);
        await dbContext.Entry(issue).Collection(item => item.Lines).LoadAsync(cancellationToken);
        return issue;
    }

    private async Task LockIssueLinesAsync(
        ProjectMaterialReturn projectReturn,
        CancellationToken cancellationToken)
    {
        foreach (var lineId in projectReturn.Lines
                     .Select(line => line.ProjectMaterialIssueLineId).Distinct().Order())
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""SELECT 1 FROM "ProjectMaterialIssueLines" WHERE "Id" = {lineId} FOR UPDATE""",
                cancellationToken);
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
                "Arşivlenmiş proje için malzeme çıkışı oluşturulamaz.");
        }
    }

    private async Task EnsureRemainingReturnableAsync(
        ProjectMaterialReturn projectReturn,
        ProjectMaterialIssue issue,
        CancellationToken cancellationToken)
    {
        var issueLines = issue.Lines.ToDictionary(line => line.Id);

        foreach (var line in projectReturn.Lines.OrderBy(line => line.ProjectMaterialIssueLineId))
        {
            if (!issueLines.TryGetValue(line.ProjectMaterialIssueLineId, out var issueLine))
            {
                throw Conflict("İade satırı kaynak çıkışın bir satırına ait değil.");
            }

            var alreadyReturned = await PostedReturnLines(projectReturn.Id)
                .Where(posted => posted.ProjectMaterialIssueLineId == line.ProjectMaterialIssueLineId)
                .SumAsync(posted => posted.Quantity, cancellationToken);
            var remaining = issueLine.Quantity - alreadyReturned;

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
    /// Decides what cost each return line recovers, independently per source issue line, mirroring
    /// <c>SupplierReturnRepository.AllocateCreditsAsync</c> but against the frozen
    /// <see cref="ProjectMaterialIssueLine.LineCost"/> instead of a receipt total.
    /// </summary>
    private async Task<Dictionary<Guid, decimal>> AllocateCreditsAsync(
        ProjectMaterialReturn projectReturn,
        ProjectMaterialIssue issue,
        CancellationToken cancellationToken)
    {
        var issueLines = issue.Lines.ToDictionary(line => line.Id);
        var allocations = new Dictionary<Guid, decimal>();

        foreach (var line in projectReturn.Lines.OrderBy(line => line.ProjectMaterialIssueLineId))
        {
            if (!issueLines.TryGetValue(line.ProjectMaterialIssueLineId, out var issueLine)
                || issueLine.LineCost is not { } frozenLineCost)
            {
                throw Conflict("İade satırı kaynak çıkışın bir satırına ait değil.");
            }

            var postedLines = PostedReturnLines(projectReturn.Id)
                .Where(posted => posted.ProjectMaterialIssueLineId == line.ProjectMaterialIssueLineId);
            var creditedSoFar = await postedLines
                .SumAsync(posted => (decimal?)posted.CreditedCost, cancellationToken) ?? 0m;
            var returnedSoFar = await postedLines
                .SumAsync(posted => (decimal?)posted.Quantity, cancellationToken) ?? 0m;

            var uncredited = Math.Max(frozenLineCost - creditedSoFar, 0m);

            allocations[line.Id] = returnedSoFar + line.Quantity == issueLine.Quantity
                ? uncredited
                : Math.Min(line.IndicativeLineTotal, uncredited);
        }

        return allocations;
    }

    private async Task<IReadOnlyCollection<StockMovement>> BuildInboundMovementsAsync(
        ProjectMaterialReturn projectReturn,
        ProjectMaterialIssue issue,
        DateTime postedAtUtc,
        CancellationToken cancellationToken)
    {
        var productIds = projectReturn.Lines.Select(line => line.ProductId).Distinct().Order().ToArray();
        var products = await dbContext.Products.Where(product => productIds.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, cancellationToken);
        var unitIds = projectReturn.Lines.Select(line => line.UnitOfMeasureId).Distinct().Order().ToArray();
        var units = await dbContext.UnitsOfMeasure.Where(unit => unitIds.Contains(unit.Id))
            .ToDictionaryAsync(unit => unit.Id, cancellationToken);
        var warehouse = await dbContext.Warehouses.FirstOrDefaultAsync(
            item => item.Id == issue.WarehouseId, cancellationToken);
        if (warehouse is null)
        {
            throw new InventoryOperationException(OperationErrorKind.Validation,
                InventoryErrorCodes.ArchivedWarehouse, "Seçilen depo bulunamadı.");
        }

        return projectReturn.Lines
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
                    StockMovementDirection.In, StockMovementKind.ProjectReturn,
                    StockMovementSourceType.ProjectReturn, projectReturn.Id, line.Id,
                    StockMovementSourceLeg.Primary, projectReturn.ReturnDate, postedAtUtc);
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

    private IQueryable<ProjectMaterialReturnLine> PostedReturnLines(Guid? excludingReturnId) =>
        dbContext.ProjectMaterialReturns.AsNoTracking()
            .Where(item => item.Status == ProjectMaterialDocumentStatus.Posted
                          && (excludingReturnId == null || item.Id != excludingReturnId))
            .SelectMany(item => item.Lines);

    private IQueryable<ProjectMaterialReturnLine> DraftLines() =>
        dbContext.ProjectMaterialReturns.AsNoTracking()
            .Where(item => item.Status == ProjectMaterialDocumentStatus.Draft)
            .SelectMany(item => item.Lines);

    private static IQueryable<ProjectMaterialReturn> Filter(
        IQueryable<ProjectMaterialReturn> query,
        ProjectMaterialReturnSearchCriteria criteria)
    {
        if (criteria.Status is { } status) query = query.Where(item => item.Status == status);
        if (criteria.ProjectMaterialIssueId is { } issue)
        {
            query = query.Where(item => item.ProjectMaterialIssueId == issue);
        }

        if (criteria.ProjectId is { } project) query = query.Where(item => item.ProjectId == project);
        if (criteria.WarehouseId is { } warehouse) query = query.Where(item => item.WarehouseId == warehouse);
        if (criteria.FromDate is { } from) query = query.Where(item => item.ReturnDate >= from);
        if (criteria.ToDate is { } to) query = query.Where(item => item.ReturnDate <= to);
        return query;
    }

    private IQueryable<ProjectMaterialReturnResponse> ToResponses(
        IQueryable<ProjectMaterialReturn> query) =>
        query.AsSplitQuery().Select(item => new ProjectMaterialReturnResponse(
            item.Id, item.ReturnNumber, item.ProjectMaterialIssueId,
            dbContext.ProjectMaterialIssues.Where(issue => issue.Id == item.ProjectMaterialIssueId)
                .Select(issue => issue.IssueNumber).First(),
            item.ProjectId,
            dbContext.Projects.Where(project => project.Id == item.ProjectId)
                .Select(project => project.Code).First(),
            dbContext.Projects.Where(project => project.Id == item.ProjectId)
                .Select(project => project.Name).First(),
            item.WarehouseId,
            dbContext.Warehouses.Where(warehouse => warehouse.Id == item.WarehouseId)
                .Select(warehouse => warehouse.Code).First(),
            dbContext.Warehouses.Where(warehouse => warehouse.Id == item.WarehouseId)
                .Select(warehouse => warehouse.Name).First(),
            item.ReturnDate, item.Note, item.Status,
            // Math.Round's two-argument overload, not decimal.Round(..., MidpointRounding), because
            // Npgsql cannot translate the three-argument overload inside a Sum() subquery
            // (SupplierReturnRepository.ToResponses uses the same workaround for the same reason).
            item.Lines.Sum(line => line.CreditedCost
                ?? Math.Round(line.Quantity * line.UnitCost, 2)),
            item.CreatedAtUtc, item.UpdatedAtUtc, item.PostedAtUtc, item.ReversedAtUtc,
            item.Lines.OrderBy(line => line.Id).Select(line => new ProjectMaterialReturnLineResponse(
                line.Id, line.ProjectMaterialIssueLineId, line.ProductId,
                dbContext.Products.Where(product => product.Id == line.ProductId)
                    .Select(product => product.Code).First(),
                dbContext.Products.Where(product => product.Id == line.ProductId)
                    .Select(product => product.Name).First(),
                line.UnitOfMeasureId,
                dbContext.UnitsOfMeasure.Where(unit => unit.Id == line.UnitOfMeasureId)
                    .Select(unit => unit.Code).First(),
                dbContext.UnitsOfMeasure.Where(unit => unit.Id == line.UnitOfMeasureId)
                    .Select(unit => unit.QuantityScale).First(),
                dbContext.Set<ProjectMaterialIssueLine>()
                    .Where(issueLine => issueLine.Id == line.ProjectMaterialIssueLineId)
                    .Select(issueLine => issueLine.Quantity).First(),
                PostedReturnQuantity(dbContext, line.ProjectMaterialIssueLineId),
                dbContext.Set<ProjectMaterialIssueLine>()
                        .Where(issueLine => issueLine.Id == line.ProjectMaterialIssueLineId)
                        .Select(issueLine => issueLine.Quantity).First()
                        - PostedReturnQuantity(dbContext, line.ProjectMaterialIssueLineId) < 0m
                    ? 0m
                    : dbContext.Set<ProjectMaterialIssueLine>()
                        .Where(issueLine => issueLine.Id == line.ProjectMaterialIssueLineId)
                        .Select(issueLine => issueLine.Quantity).First()
                        - PostedReturnQuantity(dbContext, line.ProjectMaterialIssueLineId),
                line.Quantity, line.UnitCost,
                line.CreditedCost
                    ?? decimal.Round(line.Quantity * line.UnitCost, 2, MidpointRounding.AwayFromZero)))
                .ToList()));

    /// <summary>
    /// Cumulative quantity posted, non-reversed <c>ProjectMaterialReturn</c> lines have returned
    /// against one issue line, including the return being rendered itself when it is posted.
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
