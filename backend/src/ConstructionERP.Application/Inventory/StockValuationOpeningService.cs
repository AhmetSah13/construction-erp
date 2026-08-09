using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

/// <summary>
/// Drives the valuation cutover: the one operator action that moves the system from unvalued to
/// valued (ADR-011 INV-06 section 3).
/// </summary>
/// <remarks>
/// Every authoritative decision — coverage, valued quantity, value — is taken by the repository
/// under the exclusive global valuation lock. This service does the lifecycle and master-data
/// checks that can fail cheaply before a lock is worth taking.
/// </remarks>
public sealed class StockValuationOpeningService(
    IStockValuationOpeningRepository openings,
    IProductRepository products,
    IWarehouseRepository warehouses,
    TimeProvider timeProvider)
{
    public Task<PagedResult<StockValuationOpeningResponse>> SearchAsync(
        StockValuationOpeningListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return openings.SearchAsync(
            new StockValuationOpeningSearchCriteria(
                query.Status,
                Pagination.From(query.Page, query.PageSize)),
            cancellationToken);
    }

    public Task<StockValuationStatusResponse> GetStatusAsync(
        CancellationToken cancellationToken = default) =>
        openings.GetStatusAsync(cancellationToken);

    public Task<IReadOnlyList<StockValuationCoverageResponse>> GetCoverageAsync(
        CancellationToken cancellationToken = default) =>
        openings.GetCoverageAsync(cancellationToken);

    public async Task<OperationResult<StockValuationOpeningResponse>> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var response = await openings.FindResponseAsync(id, cancellationToken);

        return response is null
            ? OperationResult.Failure<StockValuationOpeningResponse>(NotFound(id))
            : OperationResult.Success(response);
    }

    public async Task<OperationResult<StockValuationOpeningResponse>> CreateAsync(
        StockValuationOpeningWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var validationError = await ValidateRequestAsync(request, cancellationToken);
        if (validationError is not null)
        {
            return OperationResult.Failure<StockValuationOpeningResponse>(validationError);
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        var id = Guid.CreateVersion7();
        var documentNumber = StockValuationOpening.GenerateDocumentNumber(utcNow, id);
        if (await openings.DocumentNumberExistsAsync(documentNumber, cancellationToken))
        {
            return OperationResult.Failure<StockValuationOpeningResponse>(OperationError.Conflict(
                "Değerleme belge numarası kullanılıyor.",
                $"'{documentNumber}' numaralı açılış değerlemesi zaten var.",
                InventoryErrorCodes.DuplicateSource));
        }

        StockValuationOpening opening;
        try
        {
            opening = StockValuationOpening.CreateDraft(
                id, documentNumber, DetailsOf(request), utcNow);
        }
        catch (DomainRuleViolationException exception)
        {
            return OperationResult.Failure<StockValuationOpeningResponse>(Invalid(exception));
        }

        openings.Add(opening);
        await openings.SaveChangesAsync(cancellationToken);

        return OperationResult.Success(await MustLoadResponseAsync(id, cancellationToken));
    }

    public async Task<OperationResult<StockValuationOpeningResponse>> UpdateAsync(
        Guid id,
        StockValuationOpeningWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var opening = await openings.FindAsync(id, cancellationToken);
        if (opening is null)
        {
            return OperationResult.Failure<StockValuationOpeningResponse>(NotFound(id));
        }

        if (opening.Status != StockDocumentStatus.Draft)
        {
            return OperationResult.Failure<StockValuationOpeningResponse>(NotDraft());
        }

        var validationError = await ValidateRequestAsync(request, cancellationToken);
        if (validationError is not null)
        {
            return OperationResult.Failure<StockValuationOpeningResponse>(validationError);
        }

        try
        {
            await openings.SaveUpdateAsync(
                opening,
                DetailsOf(request),
                timeProvider.GetUtcNow().UtcDateTime,
                cancellationToken);
        }
        catch (DomainRuleViolationException exception)
        {
            return OperationResult.Failure<StockValuationOpeningResponse>(Invalid(exception));
        }
        catch (InventoryOperationException exception)
        {
            return OperationResult.Failure<StockValuationOpeningResponse>(
                exception.ToOperationError());
        }

        return OperationResult.Success(await MustLoadResponseAsync(id, cancellationToken));
    }

    public async Task<OperationResult<StockValuationOpeningResponse>> PostAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var opening = await openings.FindAsync(id, cancellationToken);
        if (opening is null)
        {
            return OperationResult.Failure<StockValuationOpeningResponse>(NotFound(id));
        }

        if (opening.Status != StockDocumentStatus.Draft)
        {
            return OperationResult.Failure<StockValuationOpeningResponse>(NotDraft());
        }

        try
        {
            await openings.SavePostAsync(
                opening, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        }
        catch (InventoryOperationException exception)
        {
            return OperationResult.Failure<StockValuationOpeningResponse>(
                exception.ToOperationError());
        }

        return OperationResult.Success(await MustLoadResponseAsync(id, cancellationToken));
    }

    public async Task<OperationResult<StockValuationOpeningResponse>> ReverseAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var opening = await openings.FindAsync(id, cancellationToken);
        if (opening is null)
        {
            return OperationResult.Failure<StockValuationOpeningResponse>(NotFound(id));
        }

        if (opening.Status != StockDocumentStatus.Posted)
        {
            return OperationResult.Failure<StockValuationOpeningResponse>(OperationError.Conflict(
                "Açılış değerlemesi ters çevrilemez.",
                "Yalnızca post edilmiş açılış değerlemesi ters çevrilebilir.",
                InventoryErrorCodes.InvalidLifecycle));
        }

        try
        {
            await openings.SaveReversalAsync(
                opening, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        }
        catch (InventoryOperationException exception)
        {
            return OperationResult.Failure<StockValuationOpeningResponse>(
                exception.ToOperationError());
        }

        return OperationResult.Success(await MustLoadResponseAsync(id, cancellationToken));
    }

    private async Task<OperationError?> ValidateRequestAsync(
        StockValuationOpeningWriteRequest request,
        CancellationToken cancellationToken)
    {
        foreach (var line in request.Lines!)
        {
            var product = await products.FindAsync(line.ProductId!.Value, cancellationToken);
            if (product is null || product.IsArchived)
            {
                return OperationError.Invalid(
                    "productId",
                    "Seçilen ürün bulunamadı veya arşivlenmiş.",
                    InventoryErrorCodes.ArchivedProduct);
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

    private async Task<StockValuationOpeningResponse> MustLoadResponseAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var response = await openings.FindResponseAsync(id, cancellationToken);
        return response
            ?? throw new InvalidOperationException(
                $"Stock valuation opening {id} was written but could not be reloaded.");
    }

    private static StockValuationOpeningDetails DetailsOf(
        StockValuationOpeningWriteRequest request) =>
        new(
            request.DocumentDate!.Value,
            request.Note,
            request.Lines!.Select(line => new StockValuationOpeningLineDetails(
                line.ProductId!.Value,
                line.WarehouseId!.Value,
                line.OpeningUnitCost!.Value)).ToArray());

    private static OperationError Invalid(DomainRuleViolationException exception) =>
        OperationError.Invalid("lines", exception.Message, InventoryErrorCodes.InvalidLifecycle);

    private static OperationError NotDraft() =>
        OperationError.Conflict(
            "Açılış değerlemesi değiştirilemez.",
            "Yalnızca taslak açılış değerlemesi değiştirilebilir.",
            InventoryErrorCodes.InvalidLifecycle);

    private static OperationError NotFound(Guid id) =>
        OperationError.NotFound($"{id} kimlikli açılış değerlemesi bulunamadı.");
}
