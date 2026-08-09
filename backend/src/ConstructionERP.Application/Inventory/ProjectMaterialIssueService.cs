using ConstructionERP.Application.Common;
using ConstructionERP.Application.Projects;
using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

/// <summary>
/// The project-material-issue use cases: search, read, create, update, post and reverse.
/// </summary>
/// <remarks>
/// The operator never supplies a cost: it is decided by the value ledger at post time and frozen
/// on each line under lock (ADR-011 INV-06 section 6). This service performs only the cheap
/// master-data checks; the authoritative valuation-gate, stock and cost decisions run inside the
/// posting transaction.
/// </remarks>
public sealed class ProjectMaterialIssueService(
    IProjectMaterialIssueRepository issues,
    IProjectRepository projects,
    IProductRepository products,
    IUnitOfMeasureRepository units,
    IWarehouseRepository warehouses,
    TimeProvider timeProvider)
{
    public Task<PagedResult<ProjectMaterialIssueResponse>> SearchAsync(
        ProjectMaterialIssueListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return issues.SearchAsync(new ProjectMaterialIssueSearchCriteria(
            query.Status, query.ProjectId, query.WarehouseId, query.FromDate, query.ToDate,
            Pagination.From(query.Page, query.PageSize)), cancellationToken);
    }

    public async Task<OperationResult<ProjectMaterialIssueResponse>> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var response = await issues.FindResponseAsync(id, cancellationToken);
        return response is null
            ? OperationResult.Failure<ProjectMaterialIssueResponse>(NotFound(id))
            : OperationResult.Success(response);
    }

    public async Task<OperationResult<ProjectMaterialIssueResponse>> CreateAsync(
        ProjectMaterialIssueWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var resolved = await ResolveDetailsAsync(request, cancellationToken);
        if (resolved.Error is { } error)
        {
            return OperationResult.Failure<ProjectMaterialIssueResponse>(error);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var id = Guid.CreateVersion7();
        var number = ProjectMaterialIssue.GenerateIssueNumber(now, id);
        if (await issues.IssueNumberExistsAsync(number, cancellationToken))
        {
            return OperationResult.Failure<ProjectMaterialIssueResponse>(OperationError.Conflict(
                "Çıkış numarası kullanılıyor.", "Üretilen çıkış numarası zaten mevcut.",
                InventoryErrorCodes.DuplicateSource));
        }

        try
        {
            issues.Add(ProjectMaterialIssue.CreateDraft(id, number, resolved.Value!, now));
        }
        catch (DomainRuleViolationException exception)
        {
            return InvalidLines(exception);
        }

        await issues.SaveChangesAsync(cancellationToken);
        return OperationResult.Success(await MustLoadAsync(id, cancellationToken));
    }

    public async Task<OperationResult<ProjectMaterialIssueResponse>> UpdateAsync(
        Guid id,
        ProjectMaterialIssueWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var issue = await issues.FindAsync(id, cancellationToken);
        if (issue is null)
        {
            return OperationResult.Failure<ProjectMaterialIssueResponse>(NotFound(id));
        }

        if (issue.Status != ProjectMaterialDocumentStatus.Draft)
        {
            return LifecycleFailure("Yalnızca taslak proje malzeme çıkışı değiştirilebilir.");
        }

        var resolved = await ResolveDetailsAsync(request, cancellationToken);
        if (resolved.Error is { } error)
        {
            return OperationResult.Failure<ProjectMaterialIssueResponse>(error);
        }

        try
        {
            await issues.SaveUpdateAsync(
                issue, resolved.Value!, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        }
        catch (InventoryOperationException exception)
        {
            return OperationResult.Failure<ProjectMaterialIssueResponse>(exception.ToOperationError());
        }
        catch (DomainRuleViolationException exception)
        {
            return InvalidLines(exception);
        }

        return OperationResult.Success(await MustLoadAsync(id, cancellationToken));
    }

    public async Task<OperationResult<ProjectMaterialIssueResponse>> PostAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var issue = await issues.FindAsync(id, cancellationToken);
        if (issue is null)
        {
            return OperationResult.Failure<ProjectMaterialIssueResponse>(NotFound(id));
        }

        if (issue.Status != ProjectMaterialDocumentStatus.Draft)
        {
            return LifecycleFailure("Yalnızca taslak proje malzeme çıkışı post edilebilir.");
        }

        try
        {
            await issues.SavePostAsync(issue, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        }
        catch (InventoryOperationException exception)
        {
            return OperationResult.Failure<ProjectMaterialIssueResponse>(exception.ToOperationError());
        }
        catch (DomainRuleViolationException exception)
        {
            return InvalidLines(exception);
        }

        return OperationResult.Success(await MustLoadAsync(id, cancellationToken));
    }

    public async Task<OperationResult<ProjectMaterialIssueResponse>> ReverseAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var issue = await issues.FindAsync(id, cancellationToken);
        if (issue is null)
        {
            return OperationResult.Failure<ProjectMaterialIssueResponse>(NotFound(id));
        }

        if (issue.Status != ProjectMaterialDocumentStatus.Posted)
        {
            return LifecycleFailure(
                "Bu proje malzeme çıkışı daha önce ters çevrilmiş veya henüz post edilmemiş.");
        }

        try
        {
            await issues.SaveReversalAsync(issue, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        }
        catch (InventoryOperationException exception)
        {
            return OperationResult.Failure<ProjectMaterialIssueResponse>(exception.ToOperationError());
        }

        return OperationResult.Success(await MustLoadAsync(id, cancellationToken));
    }

    private async Task<(OperationError? Error, ProjectMaterialIssueDetails? Value)> ResolveDetailsAsync(
        ProjectMaterialIssueWriteRequest request,
        CancellationToken cancellationToken)
    {
        var project = await projects.FindAsync(request.ProjectId!.Value, cancellationToken);
        if (project is null || project.IsArchived)
        {
            return (OperationError.Invalid("projectId", "Seçilen proje bulunamadı veya arşivlenmiş.",
                InventoryErrorCodes.ArchivedProject), null);
        }

        var warehouse = await warehouses.FindAsync(request.WarehouseId!.Value, cancellationToken);
        if (warehouse is null || warehouse.IsArchived)
        {
            return (OperationError.Invalid("warehouseId", "Seçilen depo bulunamadı veya arşivlenmiş.",
                InventoryErrorCodes.ArchivedWarehouse), null);
        }

        var lines = new List<ProjectMaterialIssueLineDetails>();
        foreach (var requestLine in request.Lines!)
        {
            var product = await products.FindAsync(requestLine.ProductId!.Value, cancellationToken);
            if (product is null || product.IsArchived)
            {
                return (OperationError.Invalid("productId", "Seçilen ürün bulunamadı veya arşivlenmiş.",
                    InventoryErrorCodes.ArchivedProduct), null);
            }

            var unit = await units.FindAsync(product.BaseUnitOfMeasureId, cancellationToken);
            if (unit is null || unit.IsArchived)
            {
                return (OperationError.Invalid("unitOfMeasureId",
                    "Ürünün temel ölçü birimi bulunamadı veya arşivlenmiş.",
                    InventoryErrorCodes.ArchivedUnit), null);
            }

            try
            {
                StockMovement.ValidateQuantity(requestLine.Quantity!.Value, unit.QuantityScale);
            }
            catch (DomainRuleViolationException exception)
            {
                return (OperationError.Invalid("lines", exception.Message,
                    InventoryErrorCodes.InvalidQuantityPrecision), null);
            }

            lines.Add(new ProjectMaterialIssueLineDetails(product.Id, unit.Id, requestLine.Quantity.Value));
        }

        return (null, new ProjectMaterialIssueDetails(
            project.Id, warehouse.Id, request.IssueDate!.Value, request.Note, lines));
    }

    private async Task<ProjectMaterialIssueResponse> MustLoadAsync(
        Guid id, CancellationToken cancellationToken) =>
        await issues.FindResponseAsync(id, cancellationToken)
        ?? throw new InvalidOperationException($"Project material issue {id} could not be reloaded.");

    private static OperationResult<ProjectMaterialIssueResponse> InvalidLines(
        DomainRuleViolationException exception) =>
        OperationResult.Failure<ProjectMaterialIssueResponse>(OperationError.Invalid(
            "lines", exception.Message, InventoryErrorCodes.InvalidQuantity));

    private static OperationResult<ProjectMaterialIssueResponse> LifecycleFailure(string detail) =>
        OperationResult.Failure<ProjectMaterialIssueResponse>(OperationError.Conflict(
            "Proje malzeme çıkışı işlemi yapılamadı.", detail, InventoryErrorCodes.InvalidLifecycle));

    private static OperationError NotFound(Guid id) =>
        OperationError.NotFound($"{id} kimlikli proje malzeme çıkışı bulunamadı.");
}
