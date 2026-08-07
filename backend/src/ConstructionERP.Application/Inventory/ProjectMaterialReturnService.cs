using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

/// <summary>
/// The project-material-return use cases: search, read, create, update, post and reverse.
/// </summary>
/// <remarks>
/// A return inherits product, warehouse, base unit and unit cost from the issue line it
/// references; the operator supplies only a positive quantity (ADR-011 INV-06 section 7). The
/// cumulative-return check performed here is advisory — the authoritative one runs inside the
/// posting transaction, under the issue and issue-line locks.
/// </remarks>
public sealed class ProjectMaterialReturnService(
    IProjectMaterialReturnRepository returns,
    IProjectMaterialIssueRepository issues,
    IUnitOfMeasureRepository units,
    TimeProvider timeProvider)
{
    public Task<PagedResult<ProjectMaterialReturnResponse>> SearchAsync(
        ProjectMaterialReturnListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return returns.SearchAsync(new ProjectMaterialReturnSearchCriteria(
            query.Status, query.ProjectMaterialIssueId, query.ProjectId, query.WarehouseId,
            query.FromDate, query.ToDate,
            Pagination.From(query.Page, query.PageSize)), cancellationToken);
    }

    public async Task<OperationResult<ProjectMaterialReturnResponse>> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var response = await returns.FindResponseAsync(id, cancellationToken);
        return response is null
            ? OperationResult.Failure<ProjectMaterialReturnResponse>(NotFound(id))
            : OperationResult.Success(response);
    }

    public async Task<OperationResult<ProjectMaterialReturnResponse>> CreateAsync(
        ProjectMaterialReturnWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var resolved = await ResolveAsync(request, null, cancellationToken);
        if (resolved.Error is { } error)
        {
            return OperationResult.Failure<ProjectMaterialReturnResponse>(error);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var id = Guid.CreateVersion7();
        var number = ProjectMaterialReturn.GenerateReturnNumber(now, id);
        if (await returns.ReturnNumberExistsAsync(number, cancellationToken))
        {
            return OperationResult.Failure<ProjectMaterialReturnResponse>(OperationError.Conflict(
                "İade numarası kullanılıyor.", "Üretilen iade numarası zaten mevcut.",
                InventoryErrorCodes.DuplicateSource));
        }

        try
        {
            returns.Add(ProjectMaterialReturn.CreateDraft(
                id, number, resolved.Issue!, resolved.Details!, now));
        }
        catch (DomainRuleViolationException exception)
        {
            return InvalidLines(exception);
        }

        await returns.SaveChangesAsync(cancellationToken);
        return OperationResult.Success(await MustLoadAsync(id, cancellationToken));
    }

    public async Task<OperationResult<ProjectMaterialReturnResponse>> UpdateAsync(
        Guid id,
        ProjectMaterialReturnWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var projectReturn = await returns.FindAsync(id, cancellationToken);
        if (projectReturn is null)
        {
            return OperationResult.Failure<ProjectMaterialReturnResponse>(NotFound(id));
        }

        if (projectReturn.Status != ProjectMaterialDocumentStatus.Draft)
        {
            return LifecycleFailure("Yalnızca taslak proje malzeme iadesi değiştirilebilir.");
        }

        if (request.ProjectMaterialIssueId != projectReturn.ProjectMaterialIssueId)
        {
            return OperationResult.Failure<ProjectMaterialReturnResponse>(OperationError.Invalid(
                "projectMaterialIssueId", "Proje malzeme iadesinin kaynak çıkışı değiştirilemez.",
                InventoryErrorCodes.InvalidLifecycle));
        }

        var resolved = await ResolveAsync(request, id, cancellationToken);
        if (resolved.Error is { } error)
        {
            return OperationResult.Failure<ProjectMaterialReturnResponse>(error);
        }

        try
        {
            await returns.SaveUpdateAsync(
                projectReturn, resolved.Issue!, resolved.Details!,
                timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        }
        catch (InventoryOperationException exception)
        {
            return OperationResult.Failure<ProjectMaterialReturnResponse>(exception.ToOperationError());
        }
        catch (DomainRuleViolationException exception)
        {
            return InvalidLines(exception);
        }

        return OperationResult.Success(await MustLoadAsync(id, cancellationToken));
    }

    public async Task<OperationResult<ProjectMaterialReturnResponse>> PostAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var projectReturn = await returns.FindAsync(id, cancellationToken);
        if (projectReturn is null)
        {
            return OperationResult.Failure<ProjectMaterialReturnResponse>(NotFound(id));
        }

        if (projectReturn.Status != ProjectMaterialDocumentStatus.Draft)
        {
            return LifecycleFailure("Yalnızca taslak proje malzeme iadesi post edilebilir.");
        }

        try
        {
            await returns.SavePostAsync(
                projectReturn, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        }
        catch (InventoryOperationException exception)
        {
            return OperationResult.Failure<ProjectMaterialReturnResponse>(exception.ToOperationError());
        }
        catch (DomainRuleViolationException exception)
        {
            return InvalidLines(exception);
        }

        return OperationResult.Success(await MustLoadAsync(id, cancellationToken));
    }

    public async Task<OperationResult<ProjectMaterialReturnResponse>> ReverseAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var projectReturn = await returns.FindAsync(id, cancellationToken);
        if (projectReturn is null)
        {
            return OperationResult.Failure<ProjectMaterialReturnResponse>(NotFound(id));
        }

        if (projectReturn.Status != ProjectMaterialDocumentStatus.Posted)
        {
            return LifecycleFailure(
                "Bu proje malzeme iadesi daha önce ters çevrilmiş veya henüz post edilmemiş.");
        }

        try
        {
            await returns.SaveReversalAsync(
                projectReturn, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        }
        catch (InventoryOperationException exception)
        {
            return OperationResult.Failure<ProjectMaterialReturnResponse>(exception.ToOperationError());
        }

        return OperationResult.Success(await MustLoadAsync(id, cancellationToken));
    }

    private async Task<(OperationError? Error, ProjectMaterialIssue? Issue, ProjectMaterialReturnDetails? Details)>
        ResolveAsync(
            ProjectMaterialReturnWriteRequest request,
            Guid? excludingReturnId,
            CancellationToken cancellationToken)
    {
        var issue = await issues.FindAsync(request.ProjectMaterialIssueId!.Value, cancellationToken);
        if (issue is null)
        {
            return (OperationError.Invalid("projectMaterialIssueId",
                "Kaynak proje malzeme çıkışı bulunamadı.",
                InventoryErrorCodes.SourceIssueNotPosted), null, null);
        }

        if (issue.Status != ProjectMaterialDocumentStatus.Posted)
        {
            return (OperationError.Invalid("projectMaterialIssueId",
                "Proje malzeme iadesi yalnızca post edilmiş bir çıkışa yapılabilir.",
                InventoryErrorCodes.SourceIssueNotPosted), null, null);
        }

        var sourceLines = issue.Lines.ToDictionary(line => line.Id);
        var lines = new List<ProjectMaterialReturnLineDetails>();

        foreach (var requestLine in request.Lines!)
        {
            if (!sourceLines.TryGetValue(
                    requestLine.ProjectMaterialIssueLineId!.Value, out var sourceLine))
            {
                return (OperationError.Invalid("lines",
                    "Her iade satırı kaynak çıkışın bir satırına ait olmalıdır.",
                    InventoryErrorCodes.InvalidLifecycle), null, null);
            }

            var unit = await units.FindAsync(sourceLine.UnitOfMeasureId, cancellationToken);
            if (unit is null)
            {
                return (OperationError.Invalid("lines",
                    "Çıkış satırının ölçü birimi bulunamadı.",
                    InventoryErrorCodes.ArchivedUnit), null, null);
            }

            try
            {
                StockMovement.ValidateQuantity(requestLine.Quantity!.Value, unit.QuantityScale);
            }
            catch (DomainRuleViolationException exception)
            {
                return (OperationError.Invalid("lines", exception.Message,
                    InventoryErrorCodes.InvalidQuantityPrecision), null, null);
            }

            // Advisory: the same rule is re-evaluated under lock when the return is posted, so
            // two drafts cannot both slip past it.
            var alreadyReturned = await returns.SumPostedQuantityForIssueLineAsync(
                sourceLine.Id, excludingReturnId, cancellationToken);
            var remaining = sourceLine.Quantity - alreadyReturned;
            if (requestLine.Quantity.Value > remaining)
            {
                return (RemainingQuantityError(remaining), null, null);
            }

            lines.Add(new ProjectMaterialReturnLineDetails(sourceLine.Id, requestLine.Quantity.Value));
        }

        return (null, issue, new ProjectMaterialReturnDetails(
            request.ReturnDate!.Value, request.Note, lines));
    }

    private async Task<ProjectMaterialReturnResponse> MustLoadAsync(
        Guid id, CancellationToken cancellationToken) =>
        await returns.FindResponseAsync(id, cancellationToken)
        ?? throw new InvalidOperationException($"Project material return {id} could not be reloaded.");

    private static OperationResult<ProjectMaterialReturnResponse> InvalidLines(
        DomainRuleViolationException exception) =>
        OperationResult.Failure<ProjectMaterialReturnResponse>(OperationError.Invalid(
            "lines", exception.Message, InventoryErrorCodes.InvalidQuantity));

    private static OperationError RemainingQuantityError(decimal remaining) =>
        OperationError.Invalid(
            "lines",
            $"İade miktarı kalan iade edilebilir miktarı aşıyor. Kalan miktar: {remaining}.",
            InventoryErrorCodes.ReturnQuantityExceeded);

    private static OperationResult<ProjectMaterialReturnResponse> LifecycleFailure(string detail) =>
        OperationResult.Failure<ProjectMaterialReturnResponse>(OperationError.Conflict(
            "Proje malzeme iadesi işlemi yapılamadı.", detail, InventoryErrorCodes.InvalidLifecycle));

    private static OperationError NotFound(Guid id) =>
        OperationError.NotFound($"{id} kimlikli proje malzeme iadesi bulunamadı.");
}
