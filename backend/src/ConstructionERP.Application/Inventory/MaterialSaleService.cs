using ConstructionERP.Application.Common;
using ConstructionERP.Application.Finance;
using ConstructionERP.Application.Parties;
using ConstructionERP.Application.Projects;
using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Inventory;
using ConstructionERP.Domain.Parties;

namespace ConstructionERP.Application.Inventory;

/// <summary>
/// The material-sale use cases: search, read, create, update, post and reverse.
/// </summary>
/// <remarks>
/// The operator never supplies a cost of goods sold: it is decided by the value ledger at post
/// time and frozen on each line under lock, exactly like <see cref="ProjectMaterialIssueService"/>.
/// This service performs only the cheap master-data checks; the authoritative valuation-gate,
/// stock, cost and Finance decisions run inside the posting transaction.
/// </remarks>
public sealed class MaterialSaleService(
    IMaterialSaleRepository sales,
    IPartyRepository parties,
    IProjectRepository projects,
    IProductRepository products,
    IUnitOfMeasureRepository units,
    IWarehouseRepository warehouses,
    IFinancialAccountRepository financialAccounts,
    TimeProvider timeProvider)
{
    public Task<PagedResult<MaterialSaleResponse>> SearchAsync(
        MaterialSaleListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return sales.SearchAsync(new MaterialSaleSearchCriteria(
            query.Status, query.CustomerPartyId, query.ProjectId, query.WarehouseId,
            query.FromDate, query.ToDate,
            Pagination.From(query.Page, query.PageSize)), cancellationToken);
    }

    public async Task<OperationResult<MaterialSaleResponse>> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var response = await sales.FindResponseAsync(id, cancellationToken);
        return response is null
            ? OperationResult.Failure<MaterialSaleResponse>(NotFound(id))
            : OperationResult.Success(response);
    }

    public async Task<OperationResult<MaterialSaleResponse>> CreateAsync(
        MaterialSaleWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var resolved = await ResolveDetailsAsync(request, cancellationToken);
        if (resolved.Error is { } error)
        {
            return OperationResult.Failure<MaterialSaleResponse>(error);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var id = Guid.CreateVersion7();
        var number = MaterialSale.GenerateSaleNumber(now, id);
        if (await sales.SaleNumberExistsAsync(number, cancellationToken))
        {
            return OperationResult.Failure<MaterialSaleResponse>(OperationError.Conflict(
                "Satış numarası kullanılıyor.", "Üretilen satış numarası zaten mevcut.",
                InventoryErrorCodes.DuplicateSource));
        }

        try
        {
            sales.Add(MaterialSale.CreateDraft(id, number, resolved.Value!, now));
        }
        catch (DomainRuleViolationException exception)
        {
            return InvalidLines(exception);
        }

        await sales.SaveChangesAsync(cancellationToken);
        return OperationResult.Success(await MustLoadAsync(id, cancellationToken));
    }

    public async Task<OperationResult<MaterialSaleResponse>> UpdateAsync(
        Guid id,
        MaterialSaleWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var sale = await sales.FindAsync(id, cancellationToken);
        if (sale is null)
        {
            return OperationResult.Failure<MaterialSaleResponse>(NotFound(id));
        }

        if (sale.Status != SalesDocumentStatus.Draft)
        {
            return LifecycleFailure("Yalnızca taslak malzeme satışı değiştirilebilir.");
        }

        var resolved = await ResolveDetailsAsync(request, cancellationToken);
        if (resolved.Error is { } error)
        {
            return OperationResult.Failure<MaterialSaleResponse>(error);
        }

        try
        {
            await sales.SaveUpdateAsync(
                sale, resolved.Value!, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        }
        catch (InventoryOperationException exception)
        {
            return OperationResult.Failure<MaterialSaleResponse>(exception.ToOperationError());
        }
        catch (DomainRuleViolationException exception)
        {
            return InvalidLines(exception);
        }

        return OperationResult.Success(await MustLoadAsync(id, cancellationToken));
    }

    public async Task<OperationResult<MaterialSaleResponse>> PostAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var sale = await sales.FindAsync(id, cancellationToken);
        if (sale is null)
        {
            return OperationResult.Failure<MaterialSaleResponse>(NotFound(id));
        }

        if (sale.Status != SalesDocumentStatus.Draft)
        {
            return LifecycleFailure("Yalnızca taslak malzeme satışı post edilebilir.");
        }

        try
        {
            await sales.SavePostAsync(sale, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        }
        catch (InventoryOperationException exception)
        {
            return OperationResult.Failure<MaterialSaleResponse>(exception.ToOperationError());
        }
        catch (DomainRuleViolationException exception)
        {
            return InvalidLines(exception);
        }

        return OperationResult.Success(await MustLoadAsync(id, cancellationToken));
    }

    public async Task<OperationResult<MaterialSaleResponse>> ReverseAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var sale = await sales.FindAsync(id, cancellationToken);
        if (sale is null)
        {
            return OperationResult.Failure<MaterialSaleResponse>(NotFound(id));
        }

        if (sale.Status != SalesDocumentStatus.Posted)
        {
            return LifecycleFailure("Bu malzeme satışı daha önce ters çevrilmiş veya henüz post edilmemiş.");
        }

        try
        {
            await sales.SaveReversalAsync(sale, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        }
        catch (InventoryOperationException exception)
        {
            return OperationResult.Failure<MaterialSaleResponse>(exception.ToOperationError());
        }

        return OperationResult.Success(await MustLoadAsync(id, cancellationToken));
    }

    private async Task<(OperationError? Error, MaterialSaleDetails? Value)> ResolveDetailsAsync(
        MaterialSaleWriteRequest request,
        CancellationToken cancellationToken)
    {
        var customer = await parties.FindAsync(request.CustomerPartyId!.Value, cancellationToken);
        if (customer is null || !customer.IsAssignable)
        {
            return (OperationError.Invalid("customerPartyId",
                "Seçilen müşteri bulunamadı veya arşivlenmiş.",
                InventoryErrorCodes.ArchivedCustomer), null);
        }

        if (!customer.HasRole(PartyRole.Customer))
        {
            return (OperationError.Invalid("customerPartyId",
                "Seçilen taraf Müşteri rolüne sahip olmalıdır.",
                InventoryErrorCodes.ArchivedCustomer), null);
        }

        if (request.ProjectId is { } projectId)
        {
            var project = await projects.FindAsync(projectId, cancellationToken);
            if (project is null || project.IsArchived)
            {
                return (OperationError.Invalid("projectId", "Seçilen proje bulunamadı veya arşivlenmiş.",
                    InventoryErrorCodes.ArchivedProject), null);
            }
        }

        var warehouse = await warehouses.FindAsync(request.WarehouseId!.Value, cancellationToken);
        if (warehouse is null || warehouse.IsArchived)
        {
            return (OperationError.Invalid("warehouseId", "Seçilen depo bulunamadı veya arşivlenmiş.",
                InventoryErrorCodes.ArchivedWarehouse), null);
        }

        if (request.CashAmount is > 0m)
        {
            var account = await financialAccounts.FindAsync(request.FinancialAccountId!.Value, cancellationToken);
            if (account is null || !account.IsAssignable)
            {
                return (OperationError.Invalid("financialAccountId",
                    "Seçilen kasa/banka hesabı bulunamadı veya arşivlenmiş.",
                    InventoryErrorCodes.ArchivedWarehouse), null);
            }

            if (!string.Equals(account.Currency, Currencies.Try, StringComparison.OrdinalIgnoreCase))
            {
                return (OperationError.Invalid("financialAccountId",
                    "Nakit tahsilat hesabı TRY para biriminde olmalıdır.",
                    InventoryErrorCodes.InvalidCashAmount), null);
            }
        }

        var lines = new List<MaterialSaleLineDetails>();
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

            lines.Add(new MaterialSaleLineDetails(
                product.Id, unit.Id, requestLine.Quantity.Value, requestLine.UnitPrice!.Value));
        }

        return (null, new MaterialSaleDetails(
            customer.Id, request.ProjectId, warehouse.Id, request.SaleDate!.Value,
            request.ExternalReference, request.Note, request.CashAmount!.Value,
            request.FinancialAccountId, lines));
    }

    private async Task<MaterialSaleResponse> MustLoadAsync(
        Guid id, CancellationToken cancellationToken) =>
        await sales.FindResponseAsync(id, cancellationToken)
        ?? throw new InvalidOperationException($"Material sale {id} could not be reloaded.");

    private static OperationResult<MaterialSaleResponse> InvalidLines(
        DomainRuleViolationException exception) =>
        OperationResult.Failure<MaterialSaleResponse>(OperationError.Invalid(
            "lines", exception.Message, InventoryErrorCodes.InvalidQuantity));

    private static OperationResult<MaterialSaleResponse> LifecycleFailure(string detail) =>
        OperationResult.Failure<MaterialSaleResponse>(OperationError.Conflict(
            "Malzeme satışı işlemi yapılamadı.", detail, InventoryErrorCodes.InvalidLifecycle));

    private static OperationError NotFound(Guid id) =>
        OperationError.NotFound($"{id} kimlikli malzeme satışı bulunamadı.");
}
