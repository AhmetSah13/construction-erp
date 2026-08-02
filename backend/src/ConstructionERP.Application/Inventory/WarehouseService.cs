using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

/// <summary>
/// The Warehouses use cases: search, read, create, update, archive and restore.
/// </summary>
/// <remarks>
/// Uniqueness of the code needs the database and therefore cannot live in the validator or the
/// entity; it is decided here, the same way <c>ProjectService</c> decides project code
/// uniqueness. The default "Ana Depo" warehouse (ADR-011) is created by the initial migration,
/// not by this service.
/// </remarks>
public sealed class WarehouseService(IWarehouseRepository warehouses, TimeProvider timeProvider)
{
    public Task<PagedResult<WarehouseResponse>> SearchAsync(
        WarehouseListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return warehouses.SearchAsync(
            new WarehouseSearchCriteria(
                query.Search,
                // Archived records are excluded unless the caller asks for them.
                query.IncludeArchived ?? false,
                Pagination.From(query.Page, query.PageSize)),
            cancellationToken);
    }

    public async Task<OperationResult<WarehouseResponse>> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var warehouse = await warehouses.FindResponseAsync(id, cancellationToken);

        return warehouse is null
            ? OperationResult.Failure<WarehouseResponse>(NotFound(id))
            : OperationResult.Success(warehouse);
    }

    public async Task<OperationResult<WarehouseResponse>> CreateAsync(
        WarehouseWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (await warehouses.CodeExistsAsync(request.Code!, null, cancellationToken))
        {
            return OperationResult.Failure<WarehouseResponse>(DuplicateCode(request.Code!));
        }

        var warehouse = Warehouse.Create(DetailsOf(request), timeProvider.GetUtcNow().UtcDateTime);

        warehouses.Add(warehouse);

        await warehouses.SaveChangesAsync(cancellationToken);

        return OperationResult.Success(ToResponse(warehouse));
    }

    public async Task<OperationResult<WarehouseResponse>> UpdateAsync(
        Guid id,
        WarehouseWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var warehouse = await warehouses.FindAsync(id, cancellationToken);

        if (warehouse is null)
        {
            return OperationResult.Failure<WarehouseResponse>(NotFound(id));
        }

        if (warehouse.IsArchived)
        {
            return OperationResult.Failure<WarehouseResponse>(OperationError.Conflict(
                "Depo arşivlenmiş.",
                "Arşivlenmiş depo değiştirilemez.",
                InventoryErrorCodes.ArchivedWarehouse));
        }

        if (await warehouses.CodeExistsAsync(request.Code!, id, cancellationToken))
        {
            return OperationResult.Failure<WarehouseResponse>(DuplicateCode(request.Code!));
        }

        warehouse.Update(DetailsOf(request), timeProvider.GetUtcNow().UtcDateTime);

        await warehouses.SaveChangesAsync(cancellationToken);

        return OperationResult.Success(ToResponse(warehouse));
    }

    public async Task<OperationResult<WarehouseResponse>> ArchiveAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var warehouse = await warehouses.FindAsync(id, cancellationToken);

        if (warehouse is null)
        {
            return OperationResult.Failure<WarehouseResponse>(NotFound(id));
        }

        if (warehouse.IsArchived)
        {
            return OperationResult.Failure<WarehouseResponse>(OperationError.Conflict(
                "Depo zaten arşivlenmiş.",
                "Bu depo zaten arşivlenmiş.",
                InventoryErrorCodes.InvalidLifecycle));
        }

        warehouse.Archive(timeProvider.GetUtcNow().UtcDateTime);

        try
        {
            await warehouses.SaveArchiveAsync(warehouse, cancellationToken);
        }
        catch (InventoryOperationException exception)
        {
            return OperationResult.Failure<WarehouseResponse>(exception.ToOperationError());
        }

        return OperationResult.Success(ToResponse(warehouse));
    }

    public async Task<OperationResult<WarehouseResponse>> RestoreAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var warehouse = await warehouses.FindAsync(id, cancellationToken);

        if (warehouse is null)
        {
            return OperationResult.Failure<WarehouseResponse>(NotFound(id));
        }

        if (!warehouse.IsArchived)
        {
            return OperationResult.Failure<WarehouseResponse>(OperationError.Conflict(
                "Depo arşivlenmemiş.",
                "Bu depo arşivlenmemiş.",
                InventoryErrorCodes.InvalidLifecycle));
        }

        warehouse.Restore(timeProvider.GetUtcNow().UtcDateTime);

        await warehouses.SaveChangesAsync(cancellationToken);

        return OperationResult.Success(ToResponse(warehouse));
    }

    private static WarehouseDetails DetailsOf(WarehouseWriteRequest request) =>
        new(request.Code, request.Name);

    private static WarehouseResponse ToResponse(Warehouse warehouse) =>
        new(
            warehouse.Id,
            warehouse.Code,
            warehouse.Name,
            warehouse.IsArchived,
            warehouse.CreatedAtUtc,
            warehouse.UpdatedAtUtc);

    private static OperationError NotFound(Guid id) =>
        OperationError.NotFound($"{id} kimlikli depo bulunamadı.");

    private static OperationError DuplicateCode(string code) =>
        OperationError.Conflict(
            "Depo kodu kullanılıyor.",
            $"'{code.Trim()}' kodu başka bir depo tarafından kullanılıyor.",
            InventoryErrorCodes.DuplicateCode);
}
