using ConstructionERP.Application.Common;
using ConstructionERP.Application.Parties;
using ConstructionERP.Application.Projects;
using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Parties;

namespace ConstructionERP.Application.Finance;

public sealed class CustomerReceivableService(ICustomerReceivableRepository receivables,
    IPartyRepository parties, IProjectRepository projects, TimeProvider timeProvider)
{
    public Task<PagedResult<CustomerReceivableResponse>> SearchAsync(CustomerReceivableListQuery query,
        CancellationToken ct = default) => receivables.SearchAsync(new(query.Search,
            query.CustomerPartyId, query.ProjectId, query.Status, query.FromDate, query.ToDate,
            query.DueFromDate, query.DueToDate, Pagination.From(query.Page, query.PageSize)), ct);

    public async Task<OperationResult<CustomerReceivableResponse>> GetAsync(Guid id, CancellationToken ct = default)
    {
        var item = await receivables.FindResponseAsync(id, ct);
        return item is null ? OperationResult.Failure<CustomerReceivableResponse>(NotFound(id)) : OperationResult.Success(item);
    }

    public async Task<OperationResult<CustomerReceivableResponse>> CreateAsync(CustomerReceivableWriteRequest request, CancellationToken ct = default)
    {
        var error = await ValidateReferencesAsync(request, ct); if (error is not null) return OperationResult.Failure<CustomerReceivableResponse>(error);
        var now = timeProvider.GetUtcNow().UtcDateTime; var id = Guid.CreateVersion7();
        var number = CustomerReceivable.GenerateReceivableNumber(now, id);
        if (await receivables.NumberExistsAsync(number, ct)) return OperationResult.Failure<CustomerReceivableResponse>(OperationError.Conflict("Duplicate receivable number.", "The generated receivable number is already in use."));
        var item = CustomerReceivable.CreateDraft(id, Details(request), number, now);
        receivables.Add(item); await receivables.SaveChangesAsync(ct);
        return OperationResult.Success((await receivables.FindResponseAsync(id, ct))!);
    }

    public async Task<OperationResult<CustomerReceivableResponse>> UpdateAsync(Guid id, CustomerReceivableWriteRequest request, CancellationToken ct = default)
    {
        var item = await receivables.FindAsync(id, ct);
        if (item is null) return OperationResult.Failure<CustomerReceivableResponse>(NotFound(id));
        if (item.IsInventoryOwned) return InventoryOwnedConflict();
        if (item.Status != ReceivableStatus.Draft) return OperationResult.Failure<CustomerReceivableResponse>(OperationError.Conflict("Receivable is not a draft.", "Only a draft receivable can be modified."));
        var error = await ValidateReferencesAsync(request, ct); if (error is not null) return OperationResult.Failure<CustomerReceivableResponse>(error);
        item.Update(Details(request), timeProvider.GetUtcNow().UtcDateTime); await receivables.SaveChangesAsync(ct);
        return OperationResult.Success((await receivables.FindResponseAsync(id, ct))!);
    }

    public async Task<OperationResult<CustomerReceivableResponse>> PostAsync(Guid id, CancellationToken ct = default)
    {
        var item = await receivables.FindAsync(id, ct);
        if (item is null) return OperationResult.Failure<CustomerReceivableResponse>(NotFound(id));
        if (item.IsInventoryOwned) return InventoryOwnedConflict();
        if (item.Status != ReceivableStatus.Draft) return OperationResult.Failure<CustomerReceivableResponse>(OperationError.Conflict("Receivable cannot be posted.", "Only a draft receivable can be posted."));
        var request = new CustomerReceivableWriteRequest(item.CustomerPartyId, item.ProjectId, item.ReceivableDate, item.DueDate, item.Description, item.Amount, item.Currency);
        var error = await ValidateReferencesAsync(request, ct); if (error is not null) return OperationResult.Failure<CustomerReceivableResponse>(error);
        var now = timeProvider.GetUtcNow().UtcDateTime; item.Post(now);
        await receivables.SavePostAsync(item, FinancialMovement.ForPostedReceivable(item, now), ct);
        return OperationResult.Success((await receivables.FindResponseAsync(id, ct))!);
    }

    public async Task<OperationResult<CustomerReceivableResponse>> ReverseAsync(Guid id, CancellationToken ct = default)
    {
        var item = await receivables.FindAsync(id, ct);
        if (item is null) return OperationResult.Failure<CustomerReceivableResponse>(NotFound(id));
        if (item.IsInventoryOwned) return InventoryOwnedConflict();
        if (item.Status == ReceivableStatus.Draft) return Conflict("A draft receivable cannot be reversed.");
        if (item.Status == ReceivableStatus.Reversed) return Conflict("This receivable has already been reversed.");
        if (item.ReversalOfReceivableId is not null) return Conflict("A reversal counter-record cannot itself be reversed.");
        var now = timeProvider.GetUtcNow().UtcDateTime; item.MarkReversed(now);
        var reversalId = Guid.CreateVersion7(); var number = CustomerReceivable.GenerateReceivableNumber(now, reversalId);
        if (await receivables.NumberExistsAsync(number, ct)) return Conflict("The generated receivable number is already in use.");
        var reversal = CustomerReceivable.CreateReversal(reversalId, item, number, now);
        try { await receivables.SaveReversalAsync(item, reversal, FinancialMovement.ForReversedReceivable(item, reversal, now), ct); }
        catch (InvalidOperationException ex) { return Conflict(ex.Message); }
        return OperationResult.Success((await receivables.FindResponseAsync(id, ct))!);
    }

    private async Task<OperationError?> ValidateReferencesAsync(CustomerReceivableWriteRequest request, CancellationToken ct)
    {
        var customer = await parties.FindAsync(request.CustomerPartyId!.Value, ct);
        if (customer is null) return OperationError.Invalid("customerPartyId", "The selected customer does not exist.");
        if (!customer.IsAssignable) return OperationError.Invalid("customerPartyId", "The selected customer is archived.");
        if (!customer.HasRole(PartyRole.Customer)) return OperationError.Invalid("customerPartyId", "The selected party must have the Customer role.");
        if (request.ProjectId is not { } projectId) return null;
        var project = await projects.FindAsync(projectId, ct);
        if (project is null) return OperationError.Invalid("projectId", "The selected project does not exist.");
        return project.IsArchived ? OperationError.Invalid("projectId", "The selected project is archived.") : null;
    }
    private static CustomerReceivableDetails Details(CustomerReceivableWriteRequest r) => new(r.CustomerPartyId!.Value, r.ProjectId, r.ReceivableDate!.Value, r.DueDate, r.Description, r.Amount!.Value, r.Currency);
    private static OperationError NotFound(Guid id) => OperationError.NotFound($"No customer receivable exists with identifier {id}.");
    private static OperationResult<CustomerReceivableResponse> Conflict(string detail) => OperationResult.Failure<CustomerReceivableResponse>(OperationError.Conflict("Receivable operation conflict.", detail));
    private static OperationResult<CustomerReceivableResponse> InventoryOwnedConflict() =>
        OperationResult.Failure<CustomerReceivableResponse>(OperationError.Conflict(
            "Satış alacağı değiştirilemez.",
            "Malzeme satışından üretilen alacak yalnızca satış belgesi üzerinden yönetilebilir.",
            "material_sale_owned_receivable"));
}
