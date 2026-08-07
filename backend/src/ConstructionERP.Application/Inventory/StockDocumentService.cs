using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

public sealed class StockDocumentService(
    IStockDocumentRepository documents,
    IProductRepository products,
    IUnitOfMeasureRepository unitsOfMeasure,
    IWarehouseRepository warehouses,
    TimeProvider timeProvider)
{
    public Task<PagedResult<StockDocumentResponse>> SearchAsync(
        StockDocumentType type,
        StockDocumentListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return documents.SearchAsync(
            new StockDocumentSearchCriteria(
                type,
                query.Status,
                query.FromDate,
                query.ToDate,
                Pagination.From(query.Page, query.PageSize)),
            cancellationToken);
    }

    public async Task<OperationResult<StockDocumentResponse>> GetAsync(
        Guid id,
        StockDocumentType type,
        CancellationToken cancellationToken = default)
    {
        var response = await documents.FindResponseAsync(id, cancellationToken);

        return response is null || response.Type != type
            ? OperationResult.Failure<StockDocumentResponse>(NotFound(id))
            : OperationResult.Success(response);
    }

    public async Task<OperationResult<StockDocumentResponse>> CreateAsync(
        StockDocumentType type,
        StockDocumentWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var validationError = await ValidateRequestAsync(type, request, cancellationToken);
        if (validationError is not null)
        {
            return OperationResult.Failure<StockDocumentResponse>(validationError);
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        var id = Guid.CreateVersion7();
        var documentNumber = StockDocument.GenerateDocumentNumber(type, utcNow, id);
        if (await documents.DocumentNumberExistsAsync(documentNumber, cancellationToken))
        {
            return OperationResult.Failure<StockDocumentResponse>(OperationError.Conflict(
                "Stok belge numarası kullanılıyor.",
                $"'{documentNumber}' numaralı stok belgesi zaten var.",
                InventoryErrorCodes.DuplicateSource));
        }

        var document = StockDocument.CreateDraft(
            id, documentNumber, type, DetailsOf(request), utcNow);
        documents.Add(document);
        await documents.SaveChangesAsync(cancellationToken);

        return OperationResult.Success(await MustLoadResponseAsync(id, cancellationToken));
    }

    public async Task<OperationResult<StockDocumentResponse>> UpdateAsync(
        Guid id,
        StockDocumentType type,
        StockDocumentWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var document = await documents.FindAsync(id, cancellationToken);
        if (document is null || document.Type != type)
        {
            return OperationResult.Failure<StockDocumentResponse>(NotFound(id));
        }

        if (document.Status != StockDocumentStatus.Draft)
        {
            return OperationResult.Failure<StockDocumentResponse>(OperationError.Conflict(
                "Stok belgesi değiştirilemez.",
                "Yalnızca taslak stok belgesi değiştirilebilir.",
                InventoryErrorCodes.InvalidLifecycle));
        }

        var validationError = await ValidateRequestAsync(type, request, cancellationToken);
        if (validationError is not null)
        {
            return OperationResult.Failure<StockDocumentResponse>(validationError);
        }

        document.Update(DetailsOf(request), timeProvider.GetUtcNow().UtcDateTime);
        await documents.SaveChangesAsync(cancellationToken);

        return OperationResult.Success(await MustLoadResponseAsync(id, cancellationToken));
    }

    public async Task<OperationResult<StockDocumentResponse>> PostAsync(
        Guid id,
        StockDocumentType type,
        CancellationToken cancellationToken = default)
    {
        var document = await documents.FindAsync(id, cancellationToken);
        if (document is null || document.Type != type)
        {
            return OperationResult.Failure<StockDocumentResponse>(NotFound(id));
        }

        if (document.Status != StockDocumentStatus.Draft)
        {
            return OperationResult.Failure<StockDocumentResponse>(OperationError.Conflict(
                "Stok belgesi post edilemez.",
                "Yalnızca taslak stok belgesi post edilebilir.",
                InventoryErrorCodes.InvalidLifecycle));
        }

        var movementsOrError = await BuildPostMovementsAsync(document, cancellationToken);
        if (movementsOrError.Error is { } error)
        {
            return OperationResult.Failure<StockDocumentResponse>(error);
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        document.Post(utcNow);

        try
        {
            await documents.SavePostAsync(document, movementsOrError.Value, cancellationToken);
        }
        catch (InventoryOperationException exception)
        {
            return OperationResult.Failure<StockDocumentResponse>(exception.ToOperationError());
        }

        return OperationResult.Success(await MustLoadResponseAsync(id, cancellationToken));
    }

    public async Task<OperationResult<StockDocumentResponse>> ReverseAsync(
        Guid id,
        StockDocumentType type,
        CancellationToken cancellationToken = default)
    {
        var document = await documents.FindAsync(id, cancellationToken);
        if (document is null || document.Type != type)
        {
            return OperationResult.Failure<StockDocumentResponse>(NotFound(id));
        }

        if (document.Status == StockDocumentStatus.Draft)
        {
            return OperationResult.Failure<StockDocumentResponse>(OperationError.Conflict(
                "Stok belgesi ters çevrilemez.",
                "Taslak stok belgesi ters çevrilemez.",
                InventoryErrorCodes.InvalidLifecycle));
        }

        if (document.Status == StockDocumentStatus.Reversed)
        {
            return OperationResult.Failure<StockDocumentResponse>(OperationError.Conflict(
                "Stok belgesi zaten ters çevrilmiş.",
                "Bu stok belgesi daha önce ters çevrilmiş.",
                InventoryErrorCodes.InvalidLifecycle));
        }

        var originals = await documents.GetMovementsForDocumentAsync(id, cancellationToken);
        if (originals.Count == 0)
        {
            return OperationResult.Failure<StockDocumentResponse>(OperationError.Conflict(
                "Stok belgesi ters çevrilemez.",
                "Post edilmiş stok hareketi bulunamadı.",
                InventoryErrorCodes.InvalidLifecycle));
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        document.MarkReversed(utcNow);
        var reversals = originals
            .OrderBy(movement => movement.SourceLineId)
            .Select(movement => StockMovement.CreateReversal(
                Guid.CreateVersion7(),
                movement,
                SourceTypeOf(document.Type),
                document.Id,
                movement.Id,
                StockMovementSourceLeg.Primary,
                document.DocumentDate,
                utcNow))
            .ToArray();

        try
        {
            await documents.SaveReversalAsync(document, reversals, cancellationToken);
        }
        catch (InventoryOperationException exception)
        {
            return OperationResult.Failure<StockDocumentResponse>(exception.ToOperationError());
        }
        catch (InvalidOperationException exception)
        {
            return OperationResult.Failure<StockDocumentResponse>(OperationError.Conflict(
                "Stok belgesi ters çevrilemez.",
                exception.Message,
                InventoryErrorCodes.InvalidLifecycle));
        }

        return OperationResult.Success(await MustLoadResponseAsync(id, cancellationToken));
    }

    private async Task<OperationResult<IReadOnlyCollection<StockMovement>>> BuildPostMovementsAsync(
        StockDocument document,
        CancellationToken cancellationToken)
    {
        var productsById = new Dictionary<Guid, Product>();
        var unitsById = new Dictionary<Guid, UnitOfMeasure>();
        var warehousesById = new Dictionary<Guid, Warehouse>();

        foreach (var line in document.Lines)
        {
            if (!productsById.TryGetValue(line.ProductId, out var product))
            {
                product = await products.FindAsync(line.ProductId, cancellationToken);
                if (product is null || product.IsArchived)
                {
                    return OperationResult.Failure<IReadOnlyCollection<StockMovement>>(
                        OperationError.Invalid(
                            "productId",
                            "Seçilen ürün bulunamadı veya arşivlenmiş.",
                            InventoryErrorCodes.ArchivedProduct));
                }

                productsById.Add(product.Id, product);
            }

            if (!unitsById.TryGetValue(product.BaseUnitOfMeasureId, out var unit))
            {
                unit = await unitsOfMeasure.FindAsync(product.BaseUnitOfMeasureId, cancellationToken);
                if (unit is null || unit.IsArchived)
                {
                    return OperationResult.Failure<IReadOnlyCollection<StockMovement>>(
                        OperationError.Invalid(
                            "unitOfMeasureId",
                            "Ürünün temel ölçü birimi bulunamadı veya arşivlenmiş.",
                            InventoryErrorCodes.ArchivedUnit));
                }

                unitsById.Add(unit.Id, unit);
            }

            if (!warehousesById.TryGetValue(line.WarehouseId, out var warehouse))
            {
                warehouse = await warehouses.FindAsync(line.WarehouseId, cancellationToken);
                if (warehouse is null || warehouse.IsArchived)
                {
                    return OperationResult.Failure<IReadOnlyCollection<StockMovement>>(
                        OperationError.Invalid(
                            "warehouseId",
                            "Seçilen depo bulunamadı veya arşivlenmiş.",
                            InventoryErrorCodes.ArchivedWarehouse));
                }

                warehousesById.Add(warehouse.Id, warehouse);
            }
        }

        var postedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        var movements = document.Lines
            .OrderBy(line => line.ProductId)
            .ThenBy(line => line.WarehouseId)
            .ThenBy(line => line.Id)
            .Select(line =>
            {
                var product = productsById[line.ProductId];
                var unit = unitsById[product.BaseUnitOfMeasureId];
                var warehouse = warehousesById[line.WarehouseId];
                return StockMovement.Create(
                    Guid.CreateVersion7(),
                    product,
                    unit,
                    warehouse,
                    line.Quantity,
                    line.Direction,
                    KindOf(document.Type),
                    SourceTypeOf(document.Type),
                    document.Id,
                    line.Id,
                    StockMovementSourceLeg.Primary,
                    document.DocumentDate,
                    postedAtUtc);
            })
            .ToArray();

        return OperationResult.Success<IReadOnlyCollection<StockMovement>>(movements);
    }

    private async Task<OperationError?> ValidateRequestAsync(
        StockDocumentType type,
        StockDocumentWriteRequest request,
        CancellationToken cancellationToken)
    {
        if (type == StockDocumentType.OpeningStock
            && request.ReasonCode is not StockAdjustmentReasonCode.OpeningBalance)
        {
            return OperationError.Invalid(
                "reasonCode",
                "Açılış stoku için neden kodu OpeningBalance olmalıdır.",
                InventoryErrorCodes.InvalidLifecycle);
        }

        if (type == StockDocumentType.Adjustment
            && request.ReasonCode is StockAdjustmentReasonCode.OpeningBalance)
        {
            return OperationError.Invalid(
                "reasonCode",
                "OpeningBalance yalnızca açılış stoku belgelerinde kullanılabilir.",
                InventoryErrorCodes.InvalidLifecycle);
        }

        foreach (var line in request.Lines!)
        {
            if (type == StockDocumentType.OpeningStock
                && line.Direction is not StockMovementDirection.In)
            {
                return OperationError.Invalid(
                    "direction",
                    "Açılış stoku satırları yalnızca stok girişi olabilir.",
                    InventoryErrorCodes.InvalidLifecycle);
            }

            // An opening-stock line is always a new inbound, so its cost is required outright
            // (ADR-011 INV-06 section 4). An inbound adjustment line may be drafted without one:
            // whether it is required depends on whether valuation is active when it posts, which
            // is decided under the valuation lock at post time.
            if (type == StockDocumentType.OpeningStock && line.UnitCost is null)
            {
                return OperationError.Invalid(
                    "unitCost",
                    "Bu satır için birim maliyet zorunludur.",
                    InventoryErrorCodes.MissingUnitCost);
            }

            var product = await products.FindAsync(line.ProductId!.Value, cancellationToken);
            if (product is null || product.IsArchived)
            {
                return OperationError.Invalid(
                    "productId",
                    "Seçilen ürün bulunamadı veya arşivlenmiş.",
                    InventoryErrorCodes.ArchivedProduct);
            }

            var unit = await unitsOfMeasure.FindAsync(product.BaseUnitOfMeasureId, cancellationToken);
            if (unit is null || unit.IsArchived)
            {
                return OperationError.Invalid(
                    "unitOfMeasureId",
                    "Ürünün temel ölçü birimi bulunamadı veya arşivlenmiş.",
                    InventoryErrorCodes.ArchivedUnit);
            }

            try
            {
                StockMovement.ValidateQuantity(line.Quantity!.Value, unit.QuantityScale);
            }
            catch (Domain.Common.DomainRuleViolationException)
            {
                return OperationError.Invalid(
                    "quantity",
                    "Miktar, ölçü biriminin izin verdiği ondalık basamak sayısını aşıyor.",
                    InventoryErrorCodes.InvalidQuantityPrecision);
            }

            var warehouse = await warehouses.FindAsync(line.WarehouseId!.Value, cancellationToken);
            if (warehouse is null || warehouse.IsArchived)
            {
                return OperationError.Invalid(
                    "warehouseId",
                    "Seçilen depo bulunamadı veya arşivlenmiş.",
                    InventoryErrorCodes.ArchivedWarehouse);
            }
        }

        return null;
    }

    private async Task<StockDocumentResponse> MustLoadResponseAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var response = await documents.FindResponseAsync(id, cancellationToken);
        return response
            ?? throw new InvalidOperationException(
                $"Stock document {id} was written but could not be reloaded.");
    }

    private static StockDocumentDetails DetailsOf(StockDocumentWriteRequest request) =>
        new(
            request.DocumentDate!.Value,
            request.ReasonCode!.Value,
            request.Note,
            request.Lines!.Select(line => new StockDocumentLineDetails(
                line.ProductId!.Value,
                line.WarehouseId!.Value,
                line.Quantity!.Value,
                line.Direction!.Value,
                line.UnitCost)).ToArray());

    private static StockMovementKind KindOf(StockDocumentType type) =>
        type == StockDocumentType.OpeningStock
            ? StockMovementKind.OpeningStock
            : StockMovementKind.CountAdjustment;

    private static StockMovementSourceType SourceTypeOf(StockDocumentType type) =>
        type == StockDocumentType.OpeningStock
            ? StockMovementSourceType.OpeningStock
            : StockMovementSourceType.Adjustment;

    private static OperationError NotFound(Guid id) =>
        OperationError.NotFound($"{id} kimlikli stok belgesi bulunamadı.");
}
