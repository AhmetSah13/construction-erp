using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

/// <summary>
/// The UnitsOfMeasure use cases: search, read, create, update, archive and restore.
/// </summary>
/// <remarks>
/// Uniqueness of the code needs the database and therefore cannot live in the validator or the
/// entity; it is decided here, the same way <c>ProjectService</c> decides project code
/// uniqueness.
/// </remarks>
public sealed class UnitOfMeasureService(IUnitOfMeasureRepository unitsOfMeasure, TimeProvider timeProvider)
{
    public Task<PagedResult<UnitOfMeasureResponse>> SearchAsync(
        UnitOfMeasureListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return unitsOfMeasure.SearchAsync(
            new UnitOfMeasureSearchCriteria(
                query.Search,
                // Archived records are excluded unless the caller asks for them.
                query.IncludeArchived ?? false,
                Pagination.From(query.Page, query.PageSize)),
            cancellationToken);
    }

    public async Task<OperationResult<UnitOfMeasureResponse>> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var unitOfMeasure = await unitsOfMeasure.FindResponseAsync(id, cancellationToken);

        return unitOfMeasure is null
            ? OperationResult.Failure<UnitOfMeasureResponse>(NotFound(id))
            : OperationResult.Success(unitOfMeasure);
    }

    public async Task<OperationResult<UnitOfMeasureResponse>> CreateAsync(
        UnitOfMeasureWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (await unitsOfMeasure.CodeExistsAsync(request.Code!, null, cancellationToken))
        {
            return OperationResult.Failure<UnitOfMeasureResponse>(DuplicateCode(request.Code!));
        }

        var unitOfMeasure = UnitOfMeasure.Create(DetailsOf(request), timeProvider.GetUtcNow().UtcDateTime);

        unitsOfMeasure.Add(unitOfMeasure);

        await unitsOfMeasure.SaveChangesAsync(cancellationToken);

        return OperationResult.Success(ToResponse(unitOfMeasure));
    }

    public async Task<OperationResult<UnitOfMeasureResponse>> UpdateAsync(
        Guid id,
        UnitOfMeasureWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var unitOfMeasure = await unitsOfMeasure.FindAsync(id, cancellationToken);

        if (unitOfMeasure is null)
        {
            return OperationResult.Failure<UnitOfMeasureResponse>(NotFound(id));
        }

        if (unitOfMeasure.IsArchived)
        {
            return OperationResult.Failure<UnitOfMeasureResponse>(OperationError.Conflict(
                "Ölçü birimi arşivlenmiş.",
                "Arşivlenmiş ölçü birimi değiştirilemez.",
                InventoryErrorCodes.ArchivedUnit));
        }

        if (await unitsOfMeasure.CodeExistsAsync(request.Code!, id, cancellationToken))
        {
            return OperationResult.Failure<UnitOfMeasureResponse>(DuplicateCode(request.Code!));
        }

        var previousQuantityScale = unitOfMeasure.QuantityScale;
        unitOfMeasure.Update(DetailsOf(request), timeProvider.GetUtcNow().UtcDateTime);

        try
        {
            await unitsOfMeasure.SaveUpdateAsync(unitOfMeasure, previousQuantityScale, cancellationToken);
        }
        catch (InventoryOperationException exception)
        {
            return OperationResult.Failure<UnitOfMeasureResponse>(exception.ToOperationError());
        }

        return OperationResult.Success(ToResponse(unitOfMeasure));
    }

    public async Task<OperationResult<UnitOfMeasureResponse>> ArchiveAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var unitOfMeasure = await unitsOfMeasure.FindAsync(id, cancellationToken);

        if (unitOfMeasure is null)
        {
            return OperationResult.Failure<UnitOfMeasureResponse>(NotFound(id));
        }

        if (unitOfMeasure.IsArchived)
        {
            return OperationResult.Failure<UnitOfMeasureResponse>(OperationError.Conflict(
                "Ölçü birimi zaten arşivlenmiş.",
                "Bu ölçü birimi zaten arşivlenmiş.",
                InventoryErrorCodes.InvalidLifecycle));
        }

        unitOfMeasure.Archive(timeProvider.GetUtcNow().UtcDateTime);

        try
        {
            await unitsOfMeasure.SaveArchiveAsync(unitOfMeasure, cancellationToken);
        }
        catch (InventoryOperationException exception)
        {
            return OperationResult.Failure<UnitOfMeasureResponse>(exception.ToOperationError());
        }

        return OperationResult.Success(ToResponse(unitOfMeasure));
    }

    public async Task<OperationResult<UnitOfMeasureResponse>> RestoreAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var unitOfMeasure = await unitsOfMeasure.FindAsync(id, cancellationToken);

        if (unitOfMeasure is null)
        {
            return OperationResult.Failure<UnitOfMeasureResponse>(NotFound(id));
        }

        if (!unitOfMeasure.IsArchived)
        {
            return OperationResult.Failure<UnitOfMeasureResponse>(OperationError.Conflict(
                "Ölçü birimi arşivlenmemiş.",
                "Bu ölçü birimi arşivlenmemiş.",
                InventoryErrorCodes.InvalidLifecycle));
        }

        unitOfMeasure.Restore(timeProvider.GetUtcNow().UtcDateTime);

        await unitsOfMeasure.SaveChangesAsync(cancellationToken);

        return OperationResult.Success(ToResponse(unitOfMeasure));
    }

    private static UnitOfMeasureDetails DetailsOf(UnitOfMeasureWriteRequest request) =>
        new(request.Code, request.Name, request.QuantityScale);

    private static UnitOfMeasureResponse ToResponse(UnitOfMeasure unitOfMeasure) =>
        new(
            unitOfMeasure.Id,
            unitOfMeasure.Code,
            unitOfMeasure.Name,
            unitOfMeasure.QuantityScale,
            unitOfMeasure.IsArchived,
            unitOfMeasure.CreatedAtUtc,
            unitOfMeasure.UpdatedAtUtc);

    private static OperationError NotFound(Guid id) =>
        OperationError.NotFound($"{id} kimlikli ölçü birimi bulunamadı.");

    private static OperationError DuplicateCode(string code) =>
        OperationError.Conflict(
            "Ölçü birimi kodu kullanılıyor.",
            $"'{code.Trim()}' kodu başka bir ölçü birimi tarafından kullanılıyor.",
            InventoryErrorCodes.DuplicateCode);
}
