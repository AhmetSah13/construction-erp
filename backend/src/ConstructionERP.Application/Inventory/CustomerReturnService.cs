using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

/// <summary>
/// The customer-return use cases: search, read, create, update, post and reverse.
/// </summary>
/// <remarks>
/// A return inherits product, warehouse, base unit, sale price and frozen cost from the sale line
/// it references; the operator supplies only a positive quantity (ADR-011 INV-07). The
/// cumulative-return check performed here is advisory — the authoritative one runs inside the
/// posting transaction, under the sale and sale-line locks, alongside the receivable-outstanding
/// cap the return-refund decision gate settled as credit-only.
/// </remarks>
public sealed class CustomerReturnService(
    ICustomerReturnRepository returns,
    IMaterialSaleRepository sales,
    IUnitOfMeasureRepository units,
    TimeProvider timeProvider)
{
    public Task<PagedResult<CustomerReturnResponse>> SearchAsync(
        CustomerReturnListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return returns.SearchAsync(new CustomerReturnSearchCriteria(
            query.Status, query.MaterialSaleId, query.CustomerPartyId, query.WarehouseId,
            query.FromDate, query.ToDate,
            Pagination.From(query.Page, query.PageSize)), cancellationToken);
    }

    public async Task<OperationResult<CustomerReturnResponse>> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var response = await returns.FindResponseAsync(id, cancellationToken);
        return response is null
            ? OperationResult.Failure<CustomerReturnResponse>(NotFound(id))
            : OperationResult.Success(response);
    }

    public async Task<OperationResult<CustomerReturnResponse>> CreateAsync(
        CustomerReturnWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var resolved = await ResolveAsync(request, null, cancellationToken);
        if (resolved.Error is { } error)
        {
            return OperationResult.Failure<CustomerReturnResponse>(error);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var id = Guid.CreateVersion7();
        var number = CustomerReturn.GenerateReturnNumber(now, id);
        if (await returns.ReturnNumberExistsAsync(number, cancellationToken))
        {
            return OperationResult.Failure<CustomerReturnResponse>(OperationError.Conflict(
                "İade numarası kullanılıyor.", "Üretilen iade numarası zaten mevcut.",
                InventoryErrorCodes.DuplicateSource));
        }

        try
        {
            returns.Add(CustomerReturn.CreateDraft(id, number, resolved.Sale!, resolved.Details!, now));
        }
        catch (DomainRuleViolationException exception)
        {
            return InvalidLines(exception);
        }

        await returns.SaveChangesAsync(cancellationToken);
        return OperationResult.Success(await MustLoadAsync(id, cancellationToken));
    }

    public async Task<OperationResult<CustomerReturnResponse>> UpdateAsync(
        Guid id,
        CustomerReturnWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var customerReturn = await returns.FindAsync(id, cancellationToken);
        if (customerReturn is null)
        {
            return OperationResult.Failure<CustomerReturnResponse>(NotFound(id));
        }

        if (customerReturn.Status != SalesDocumentStatus.Draft)
        {
            return LifecycleFailure("Yalnızca taslak müşteri iadesi değiştirilebilir.");
        }

        if (request.MaterialSaleId != customerReturn.MaterialSaleId)
        {
            return OperationResult.Failure<CustomerReturnResponse>(OperationError.Invalid(
                "materialSaleId", "Müşteri iadesinin kaynak satışı değiştirilemez.",
                InventoryErrorCodes.InvalidLifecycle));
        }

        var resolved = await ResolveAsync(request, id, cancellationToken);
        if (resolved.Error is { } error)
        {
            return OperationResult.Failure<CustomerReturnResponse>(error);
        }

        try
        {
            await returns.SaveUpdateAsync(
                customerReturn, resolved.Sale!, resolved.Details!,
                timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        }
        catch (InventoryOperationException exception)
        {
            return OperationResult.Failure<CustomerReturnResponse>(exception.ToOperationError());
        }
        catch (DomainRuleViolationException exception)
        {
            return InvalidLines(exception);
        }

        return OperationResult.Success(await MustLoadAsync(id, cancellationToken));
    }

    public async Task<OperationResult<CustomerReturnResponse>> PostAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var customerReturn = await returns.FindAsync(id, cancellationToken);
        if (customerReturn is null)
        {
            return OperationResult.Failure<CustomerReturnResponse>(NotFound(id));
        }

        if (customerReturn.Status != SalesDocumentStatus.Draft)
        {
            return LifecycleFailure("Yalnızca taslak müşteri iadesi post edilebilir.");
        }

        try
        {
            await returns.SavePostAsync(
                customerReturn, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        }
        catch (InventoryOperationException exception)
        {
            return OperationResult.Failure<CustomerReturnResponse>(exception.ToOperationError());
        }
        catch (DomainRuleViolationException exception)
        {
            return InvalidLines(exception);
        }

        return OperationResult.Success(await MustLoadAsync(id, cancellationToken));
    }

    public async Task<OperationResult<CustomerReturnResponse>> ReverseAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var customerReturn = await returns.FindAsync(id, cancellationToken);
        if (customerReturn is null)
        {
            return OperationResult.Failure<CustomerReturnResponse>(NotFound(id));
        }

        if (customerReturn.Status != SalesDocumentStatus.Posted)
        {
            return LifecycleFailure(
                "Bu müşteri iadesi daha önce ters çevrilmiş veya henüz post edilmemiş.");
        }

        try
        {
            await returns.SaveReversalAsync(
                customerReturn, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        }
        catch (InventoryOperationException exception)
        {
            return OperationResult.Failure<CustomerReturnResponse>(exception.ToOperationError());
        }

        return OperationResult.Success(await MustLoadAsync(id, cancellationToken));
    }

    private async Task<(OperationError? Error, MaterialSale? Sale, CustomerReturnDetails? Details)>
        ResolveAsync(
            CustomerReturnWriteRequest request,
            Guid? excludingReturnId,
            CancellationToken cancellationToken)
    {
        var sale = await sales.FindAsync(request.MaterialSaleId!.Value, cancellationToken);
        if (sale is null)
        {
            return (OperationError.Invalid("materialSaleId",
                "Kaynak malzeme satışı bulunamadı.",
                InventoryErrorCodes.SourceSaleNotPosted), null, null);
        }

        if (sale.Status != SalesDocumentStatus.Posted)
        {
            return (OperationError.Invalid("materialSaleId",
                "Müşteri iadesi yalnızca post edilmiş bir satışa yapılabilir.",
                InventoryErrorCodes.SourceSaleNotPosted), null, null);
        }

        var sourceLines = sale.Lines.ToDictionary(line => line.Id);
        var lines = new List<CustomerReturnLineDetails>();

        foreach (var requestLine in request.Lines!)
        {
            if (!sourceLines.TryGetValue(requestLine.MaterialSaleLineId!.Value, out var sourceLine))
            {
                return (OperationError.Invalid("lines",
                    "Her iade satırı kaynak satışın bir satırına ait olmalıdır.",
                    InventoryErrorCodes.InvalidLifecycle), null, null);
            }

            var unit = await units.FindAsync(sourceLine.UnitOfMeasureId, cancellationToken);
            if (unit is null)
            {
                return (OperationError.Invalid("lines",
                    "Satış satırının ölçü birimi bulunamadı.",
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
            var alreadyReturned = await returns.SumPostedQuantityForSaleLineAsync(
                sourceLine.Id, excludingReturnId, cancellationToken);
            var remaining = sourceLine.Quantity - alreadyReturned;
            if (requestLine.Quantity.Value > remaining)
            {
                return (RemainingQuantityError(remaining), null, null);
            }

            lines.Add(new CustomerReturnLineDetails(sourceLine.Id, requestLine.Quantity.Value));
        }

        return (null, sale, new CustomerReturnDetails(request.ReturnDate!.Value, request.Note, lines));
    }

    private async Task<CustomerReturnResponse> MustLoadAsync(
        Guid id, CancellationToken cancellationToken) =>
        await returns.FindResponseAsync(id, cancellationToken)
        ?? throw new InvalidOperationException($"Customer return {id} could not be reloaded.");

    private static OperationResult<CustomerReturnResponse> InvalidLines(
        DomainRuleViolationException exception) =>
        OperationResult.Failure<CustomerReturnResponse>(OperationError.Invalid(
            "lines", exception.Message, InventoryErrorCodes.InvalidQuantity));

    private static OperationError RemainingQuantityError(decimal remaining) =>
        OperationError.Invalid(
            "lines",
            $"İade miktarı kalan iade edilebilir miktarı aşıyor. Kalan miktar: {remaining}.",
            InventoryErrorCodes.ReturnQuantityExceeded);

    private static OperationResult<CustomerReturnResponse> LifecycleFailure(string detail) =>
        OperationResult.Failure<CustomerReturnResponse>(OperationError.Conflict(
            "Müşteri iadesi işlemi yapılamadı.", detail, InventoryErrorCodes.InvalidLifecycle));

    private static OperationError NotFound(Guid id) =>
        OperationError.NotFound($"{id} kimlikli müşteri iadesi bulunamadı.");
}
