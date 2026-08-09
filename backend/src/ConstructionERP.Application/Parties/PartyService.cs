using ConstructionERP.Application.Common;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Domain.Parties;

namespace ConstructionERP.Application.Parties;

/// <summary>
/// The Parties use cases: search, read, create, update, archive and restore.
/// </summary>
/// <remarks>
/// Request shape is checked by <see cref="PartyWriteRequestValidator"/> before a request
/// reaches this class, so the non-null assertions below are guaranteed by the endpoint
/// filter. What is left here is what validation cannot know on its own: whether the record
/// exists and whether its current state allows the change.
/// </remarks>
public sealed class PartyService(
    IPartyRepository parties,
    IGoodsReceiptRepository goodsReceipts,
    ISupplierReturnRepository supplierReturns,
    TimeProvider timeProvider)
{
    public Task<PagedResult<PartyResponse>> SearchAsync(
        PartyListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return parties.SearchAsync(
            new PartySearchCriteria(
                query.Search,
                query.Role,
                query.Kind,
                // Archived records are excluded unless the caller asks for them.
                query.IncludeArchived ?? false,
                Pagination.From(query.Page, query.PageSize)),
            cancellationToken);
    }

    public async Task<OperationResult<PartyResponse>> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var party = await parties.FindResponseAsync(id, cancellationToken);

        return party is null
            ? OperationResult.Failure<PartyResponse>(NotFound(id))
            : OperationResult.Success(party);
    }

    public async Task<OperationResult<PartyResponse>> CreateAsync(
        PartyWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var party = Party.Create(
            request.DisplayName!,
            request.Kind!.Value,
            request.Roles!,
            ContactDetailsOf(request),
            timeProvider.GetUtcNow().UtcDateTime);

        parties.Add(party);

        await parties.SaveChangesAsync(cancellationToken);

        return OperationResult.Success(ToResponse(party));
    }

    public async Task<OperationResult<PartyResponse>> UpdateAsync(
        Guid id,
        PartyWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var party = await parties.FindAsync(id, cancellationToken);

        if (party is null)
        {
            return OperationResult.Failure<PartyResponse>(NotFound(id));
        }

        if (party.IsArchived)
        {
            return OperationResult.Failure<PartyResponse>(OperationError.Conflict(
                "Party is archived.",
                "An archived party cannot be modified."));
        }

        party.Update(
            request.DisplayName!,
            request.Kind!.Value,
            request.Roles!,
            ContactDetailsOf(request),
            timeProvider.GetUtcNow().UtcDateTime);

        await parties.SaveChangesAsync(cancellationToken);

        return OperationResult.Success(ToResponse(party));
    }

    public async Task<OperationResult<PartyResponse>> ArchiveAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var party = await parties.FindAsync(id, cancellationToken);

        if (party is null)
        {
            return OperationResult.Failure<PartyResponse>(NotFound(id));
        }

        if (party.IsArchived)
        {
            return OperationResult.Failure<PartyResponse>(OperationError.Conflict(
                "Already archived.",
                "This party is already archived."));
        }


        if (await goodsReceipts.HasOpenDraftForSupplierAsync(id, cancellationToken))
        {
            return OperationResult.Failure<PartyResponse>(OperationError.Conflict(
                "Tedarikçi arşivlenemez.",
                "Açık taslak mal kabulü olan tedarikçi arşivlenemez.",
                InventoryErrorCodes.OpenGoodsReceipt));
        }

        if (await supplierReturns.HasOpenDraftForSupplierAsync(id, cancellationToken))
        {
            return OperationResult.Failure<PartyResponse>(OperationError.Conflict(
                "Tedarikçi arşivlenemez.",
                "Açık taslak tedarikçi iadesi olan tedarikçi arşivlenemez.",
                InventoryErrorCodes.OpenSupplierReturn));
        }

        party.Archive(timeProvider.GetUtcNow().UtcDateTime);

        await parties.SaveChangesAsync(cancellationToken);

        return OperationResult.Success(ToResponse(party));
    }

    public async Task<OperationResult<PartyResponse>> RestoreAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var party = await parties.FindAsync(id, cancellationToken);

        if (party is null)
        {
            return OperationResult.Failure<PartyResponse>(NotFound(id));
        }

        if (!party.IsArchived)
        {
            return OperationResult.Failure<PartyResponse>(OperationError.Conflict(
                "Not archived.",
                "This party is not archived."));
        }

        party.Restore(timeProvider.GetUtcNow().UtcDateTime);

        await parties.SaveChangesAsync(cancellationToken);

        return OperationResult.Success(ToResponse(party));
    }

    public static PartyResponse ToResponse(Party party)
    {
        ArgumentNullException.ThrowIfNull(party);

        return new PartyResponse(
            party.Id,
            party.DisplayName,
            party.Kind,
            [.. party.Roles],
            party.TaxNumber,
            party.TaxOffice,
            party.Email,
            party.Phone,
            party.Address,
            party.IsArchived,
            party.CreatedAtUtc,
            party.UpdatedAtUtc);
    }

    private static PartyContactDetails ContactDetailsOf(PartyWriteRequest request) =>
        new(request.TaxNumber, request.TaxOffice, request.Email, request.Phone, request.Address);

    private static OperationError NotFound(Guid id) =>
        OperationError.NotFound($"No party exists with identifier {id}.");
}
