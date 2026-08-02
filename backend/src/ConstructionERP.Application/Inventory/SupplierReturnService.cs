using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

/// <summary>
/// The supplier-return use cases: search, read, create, update, post and reverse.
/// </summary>
/// <remarks>
/// A return inherits product, warehouse, base unit and unit price from the goods receipt line it
/// references; the operator supplies only a positive quantity. The cumulative-return and
/// liability checks performed here are advisory — the authoritative ones run inside the posting
/// transaction, under the receipt, receipt-line and expense locks.
/// </remarks>
public sealed class SupplierReturnService(
    ISupplierReturnRepository returns,
    IGoodsReceiptRepository receipts,
    IUnitOfMeasureRepository units,
    TimeProvider timeProvider)
{
    public Task<PagedResult<SupplierReturnResponse>> SearchAsync(
        SupplierReturnListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return returns.SearchAsync(new SupplierReturnSearchCriteria(
            query.Status, query.GoodsReceiptId, query.SupplierPartyId, query.WarehouseId,
            query.FromDate, query.ToDate,
            Pagination.From(query.Page, query.PageSize)), cancellationToken);
    }

    public async Task<OperationResult<SupplierReturnResponse>> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var response = await returns.FindResponseAsync(id, cancellationToken);
        return response is null
            ? OperationResult.Failure<SupplierReturnResponse>(NotFound(id))
            : OperationResult.Success(response);
    }

    public async Task<OperationResult<SupplierReturnResponse>> CreateAsync(
        SupplierReturnWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var resolved = await ResolveAsync(request, null, cancellationToken);
        if (resolved.Error is { } error)
        {
            return OperationResult.Failure<SupplierReturnResponse>(error);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var id = Guid.CreateVersion7();
        var number = SupplierReturn.GenerateReturnNumber(now, id);
        if (await returns.ReturnNumberExistsAsync(number, cancellationToken))
        {
            return OperationResult.Failure<SupplierReturnResponse>(OperationError.Conflict(
                "İade numarası kullanılıyor.", "Üretilen iade numarası zaten mevcut.",
                InventoryErrorCodes.DuplicateSource));
        }

        try
        {
            returns.Add(SupplierReturn.CreateDraft(
                id, number, resolved.Receipt!, resolved.Details!, now));
        }
        catch (DomainRuleViolationException exception)
        {
            return InvalidLines(exception);
        }

        await returns.SaveChangesAsync(cancellationToken);
        return OperationResult.Success(await MustLoadAsync(id, cancellationToken));
    }

    public async Task<OperationResult<SupplierReturnResponse>> UpdateAsync(
        Guid id,
        SupplierReturnWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var supplierReturn = await returns.FindAsync(id, cancellationToken);
        if (supplierReturn is null)
        {
            return OperationResult.Failure<SupplierReturnResponse>(NotFound(id));
        }

        if (supplierReturn.Status != PurchasingDocumentStatus.Draft)
        {
            return LifecycleFailure("Yalnızca taslak tedarikçi iadesi değiştirilebilir.");
        }

        if (request.GoodsReceiptId != supplierReturn.GoodsReceiptId)
        {
            return OperationResult.Failure<SupplierReturnResponse>(OperationError.Invalid(
                "goodsReceiptId", "Tedarikçi iadesinin kaynak mal kabulü değiştirilemez.",
                InventoryErrorCodes.InvalidLifecycle));
        }

        var resolved = await ResolveAsync(request, id, cancellationToken);
        if (resolved.Error is { } error)
        {
            return OperationResult.Failure<SupplierReturnResponse>(error);
        }

        // The status check above is an unlocked fast path. SaveUpdateAsync locks the return row
        // and re-decides the lifecycle under that lock, so a post that wins the race is answered
        // with the same stable conflict instead of having its lines overwritten.
        try
        {
            await returns.SaveUpdateAsync(
                supplierReturn, resolved.Receipt!, resolved.Details!,
                timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        }
        catch (InventoryOperationException exception)
        {
            return OperationResult.Failure<SupplierReturnResponse>(exception.ToOperationError());
        }
        catch (DomainRuleViolationException exception)
        {
            return InvalidLines(exception);
        }

        return OperationResult.Success(await MustLoadAsync(id, cancellationToken));
    }

    public async Task<OperationResult<SupplierReturnResponse>> PostAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var supplierReturn = await returns.FindAsync(id, cancellationToken);
        if (supplierReturn is null)
        {
            return OperationResult.Failure<SupplierReturnResponse>(NotFound(id));
        }

        if (supplierReturn.Status != PurchasingDocumentStatus.Draft)
        {
            return LifecycleFailure("Yalnızca taslak tedarikçi iadesi post edilebilir.");
        }

        try
        {
            await returns.SavePostAsync(
                supplierReturn, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        }
        catch (InventoryOperationException exception)
        {
            return OperationResult.Failure<SupplierReturnResponse>(exception.ToOperationError());
        }
        catch (DomainRuleViolationException exception)
        {
            return InvalidLines(exception);
        }

        return OperationResult.Success(await MustLoadAsync(id, cancellationToken));
    }

    public async Task<OperationResult<SupplierReturnResponse>> ReverseAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var supplierReturn = await returns.FindAsync(id, cancellationToken);
        if (supplierReturn is null)
        {
            return OperationResult.Failure<SupplierReturnResponse>(NotFound(id));
        }

        if (supplierReturn.Status != PurchasingDocumentStatus.Posted)
        {
            return LifecycleFailure(
                "Bu tedarikçi iadesi daha önce ters çevrilmiş veya henüz post edilmemiş.");
        }

        try
        {
            await returns.SaveReversalAsync(
                supplierReturn, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        }
        catch (InventoryOperationException exception)
        {
            return OperationResult.Failure<SupplierReturnResponse>(exception.ToOperationError());
        }

        return OperationResult.Success(await MustLoadAsync(id, cancellationToken));
    }

    private async Task<(OperationError? Error, GoodsReceipt? Receipt, SupplierReturnDetails? Details)>
        ResolveAsync(
            SupplierReturnWriteRequest request,
            Guid? excludingReturnId,
            CancellationToken cancellationToken)
    {
        var receipt = await receipts.FindAsync(request.GoodsReceiptId!.Value, cancellationToken);
        if (receipt is null)
        {
            return (OperationError.Invalid("goodsReceiptId",
                "Kaynak mal kabulü bulunamadı.", InventoryErrorCodes.SourceReceiptNotPosted), null, null);
        }

        if (receipt.Status != PurchasingDocumentStatus.Posted)
        {
            return (OperationError.Invalid("goodsReceiptId",
                "Tedarikçi iadesi yalnızca post edilmiş bir mal kabulüne yapılabilir.",
                InventoryErrorCodes.SourceReceiptNotPosted), null, null);
        }

        var sourceLines = receipt.Lines.ToDictionary(line => line.Id);
        var lines = new List<SupplierReturnLineDetails>();

        foreach (var requestLine in request.Lines!)
        {
            if (!sourceLines.TryGetValue(requestLine.GoodsReceiptLineId!.Value, out var sourceLine))
            {
                return (OperationError.Invalid("lines",
                    "Her iade satırı kaynak mal kabulünün bir satırına ait olmalıdır.",
                    InventoryErrorCodes.InvalidLifecycle), null, null);
            }

            var unit = await units.FindAsync(sourceLine.UnitOfMeasureId, cancellationToken);
            if (unit is null)
            {
                return (OperationError.Invalid("lines",
                    "Mal kabulü satırının ölçü birimi bulunamadı.",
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
            var alreadyReturned = await returns.SumPostedQuantityForReceiptLineAsync(
                sourceLine.Id, excludingReturnId, cancellationToken);
            var remaining = sourceLine.Quantity - alreadyReturned;
            if (requestLine.Quantity.Value > remaining)
            {
                return (RemainingQuantityError(remaining), null, null);
            }

            lines.Add(new SupplierReturnLineDetails(sourceLine.Id, requestLine.Quantity.Value));
        }

        return (null, receipt, new SupplierReturnDetails(
            request.ReturnDate!.Value, request.ExternalReference, request.Note, lines));
    }

    private async Task<SupplierReturnResponse> MustLoadAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        await returns.FindResponseAsync(id, cancellationToken)
        ?? throw new InvalidOperationException($"Supplier return {id} could not be reloaded.");

    private static OperationResult<SupplierReturnResponse> InvalidLines(
        DomainRuleViolationException exception) =>
        OperationResult.Failure<SupplierReturnResponse>(OperationError.Invalid(
            "lines", exception.Message, InventoryErrorCodes.InvalidQuantity));

    private static OperationError RemainingQuantityError(decimal remaining) =>
        OperationError.Invalid(
            "lines",
            $"İade miktarı kalan iade edilebilir miktarı aşıyor. Kalan miktar: {remaining}.",
            InventoryErrorCodes.ReturnQuantityExceeded);

    private static OperationResult<SupplierReturnResponse> LifecycleFailure(string detail) =>
        OperationResult.Failure<SupplierReturnResponse>(OperationError.Conflict(
            "Tedarikçi iadesi işlemi yapılamadı.", detail, InventoryErrorCodes.InvalidLifecycle));

    private static OperationError NotFound(Guid id) =>
        OperationError.NotFound($"{id} kimlikli tedarikçi iadesi bulunamadı.");
}
