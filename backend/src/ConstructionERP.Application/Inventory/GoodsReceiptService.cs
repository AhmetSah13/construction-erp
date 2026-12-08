using ConstructionERP.Application.Common;
using ConstructionERP.Application.Parties;
using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Inventory;
using ConstructionERP.Domain.Parties;

namespace ConstructionERP.Application.Inventory;

public sealed class GoodsReceiptService(
    IGoodsReceiptRepository receipts,
    IPartyRepository parties,
    IProductRepository products,
    IUnitOfMeasureRepository units,
    IWarehouseRepository warehouses,
    IGoodsReceiptEventPublisher events,
    TimeProvider timeProvider)
{
    public Task<PagedResult<GoodsReceiptResponse>> SearchAsync(
        GoodsReceiptListQuery query,
        CancellationToken cancellationToken = default) =>
        receipts.SearchAsync(new GoodsReceiptSearchCriteria(
            query.Status, query.SupplierPartyId, query.WarehouseId, query.FromDate, query.ToDate,
            Pagination.From(query.Page, query.PageSize)), cancellationToken);

    public async Task<OperationResult<GoodsReceiptResponse>> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var response = await receipts.FindResponseAsync(id, cancellationToken);
        return response is null
            ? OperationResult.Failure<GoodsReceiptResponse>(NotFound(id))
            : OperationResult.Success(response);
    }

    public async Task<OperationResult<GoodsReceiptResponse>> CreateAsync(
        GoodsReceiptWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        var details = await ResolveDetailsAsync(request, cancellationToken);
        if (details.Error is { } error) return OperationResult.Failure<GoodsReceiptResponse>(error);

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var id = Guid.CreateVersion7();
        var number = GoodsReceipt.GenerateReceiptNumber(now, id);
        if (await receipts.ReceiptNumberExistsAsync(number, cancellationToken))
        {
            return OperationResult.Failure<GoodsReceiptResponse>(OperationError.Conflict(
                "Mal kabul numarası kullanılıyor.", "Üretilen mal kabul numarası zaten mevcut.",
                InventoryErrorCodes.DuplicateSource));
        }

        receipts.Add(GoodsReceipt.CreateDraft(id, number, details.Value!, now));
        await receipts.SaveChangesAsync(cancellationToken);
        return OperationResult.Success(await MustLoadAsync(id, cancellationToken));
    }

    public async Task<OperationResult<GoodsReceiptResponse>> UpdateAsync(
        Guid id,
        GoodsReceiptWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        var receipt = await receipts.FindAsync(id, cancellationToken);
        if (receipt is null) return OperationResult.Failure<GoodsReceiptResponse>(NotFound(id));
        if (receipt.Status != PurchasingDocumentStatus.Draft)
        {
            return LifecycleFailure("Yalnızca taslak mal kabulü değiştirilebilir.");
        }

        var details = await ResolveDetailsAsync(request, cancellationToken);
        if (details.Error is { } error) return OperationResult.Failure<GoodsReceiptResponse>(error);

        // The status check above is an unlocked fast path. SaveUpdateAsync locks the receipt row
        // and re-decides the lifecycle under that lock, so a post that wins the race is answered
        // with the same stable conflict instead of having its lines overwritten.
        try
        {
            await receipts.SaveUpdateAsync(
                receipt, details.Value!, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        }
        catch (InventoryOperationException exception)
        {
            return OperationResult.Failure<GoodsReceiptResponse>(exception.ToOperationError());
        }
        catch (DomainRuleViolationException exception)
        {
            return OperationResult.Failure<GoodsReceiptResponse>(OperationError.Invalid(
                "lines", exception.Message, InventoryErrorCodes.InvalidQuantity));
        }

        return OperationResult.Success(await MustLoadAsync(id, cancellationToken));
    }

    public async Task<OperationResult<GoodsReceiptResponse>> PostAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var receipt = await receipts.FindAsync(id, cancellationToken);
        if (receipt is null) return OperationResult.Failure<GoodsReceiptResponse>(NotFound(id));
        if (receipt.Status != PurchasingDocumentStatus.Draft)
        {
            return LifecycleFailure("Yalnızca taslak mal kabulü post edilebilir.");
        }

        var postedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        try
        {
            await receipts.SavePostAsync(receipt, postedAtUtc, cancellationToken);
        }
        catch (InventoryOperationException exception)
        {
            return OperationResult.Failure<GoodsReceiptResponse>(exception.ToOperationError());
        }
        catch (DomainRuleViolationException exception)
        {
            return OperationResult.Failure<GoodsReceiptResponse>(OperationError.Invalid(
                "lines", exception.Message, InventoryErrorCodes.InvalidQuantity));
        }

        // Only reached once SavePostAsync has committed. The publisher never throws, so a
        // notification problem cannot turn a committed posting into a failed request.
        await events.PublishPostedAsync(new GoodsReceiptPosted(
            Guid.CreateVersion7(), receipt.Id, receipt.ReceiptNumber, postedAtUtc));

        return OperationResult.Success(await MustLoadAsync(id, cancellationToken));
    }

    public async Task<OperationResult<GoodsReceiptResponse>> ReverseAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var receipt = await receipts.FindAsync(id, cancellationToken);
        if (receipt is null) return OperationResult.Failure<GoodsReceiptResponse>(NotFound(id));
        if (receipt.Status != PurchasingDocumentStatus.Posted)
        {
            return LifecycleFailure("Bu mal kabulü daha önce ters çevrilmiş veya henüz post edilmemiş.");
        }

        try
        {
            await receipts.SaveReversalAsync(receipt, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        }
        catch (InventoryOperationException exception)
        {
            return OperationResult.Failure<GoodsReceiptResponse>(exception.ToOperationError());
        }

        return OperationResult.Success(await MustLoadAsync(id, cancellationToken));
    }

    private async Task<(OperationError? Error, GoodsReceiptDetails? Value)> ResolveDetailsAsync(
        GoodsReceiptWriteRequest request,
        CancellationToken cancellationToken)
    {
        var supplier = await parties.FindAsync(request.SupplierPartyId!.Value, cancellationToken);
        if (supplier is null || supplier.IsArchived || !supplier.HasRole(PartyRole.Supplier))
        {
            return (OperationError.Invalid("supplierPartyId",
                "Seçilen taraf aktif bir tedarikçi değil.", InventoryErrorCodes.ArchivedSupplier), null);
        }

        var warehouse = await warehouses.FindAsync(request.WarehouseId!.Value, cancellationToken);
        if (warehouse is null || warehouse.IsArchived)
        {
            return (OperationError.Invalid("warehouseId", "Seçilen depo bulunamadı veya arşivlenmiş.",
                InventoryErrorCodes.ArchivedWarehouse), null);
        }

        var lines = new List<GoodsReceiptLineDetails>();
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
                GoodsReceiptLine.ValidateUnitPrice(requestLine.UnitPrice!.Value);
            }
            catch (DomainRuleViolationException exception)
            {
                return (OperationError.Invalid("lines", exception.Message,
                    InventoryErrorCodes.InvalidQuantityPrecision), null);
            }

            lines.Add(new GoodsReceiptLineDetails(
                product.Id, unit.Id, requestLine.Quantity.Value, requestLine.UnitPrice.Value));
        }

        return (null, new GoodsReceiptDetails(
            supplier.Id, warehouse.Id, request.ReceiptDate!.Value, request.Currency,
            request.ExternalInvoiceNumber, request.ExternalDispatchNumber,
            request.ExternalOrderReference, request.Note, lines));
    }

    private async Task<GoodsReceiptResponse> MustLoadAsync(Guid id, CancellationToken cancellationToken) =>
        await receipts.FindResponseAsync(id, cancellationToken)
        ?? throw new InvalidOperationException($"Goods receipt {id} could not be reloaded.");

    private static OperationResult<GoodsReceiptResponse> LifecycleFailure(string detail) =>
        OperationResult.Failure<GoodsReceiptResponse>(OperationError.Conflict(
            "Mal kabul işlemi yapılamadı.", detail, InventoryErrorCodes.InvalidLifecycle));

    private static OperationError NotFound(Guid id) =>
        OperationError.NotFound($"{id} kimlikli mal kabulü bulunamadı.");
}
