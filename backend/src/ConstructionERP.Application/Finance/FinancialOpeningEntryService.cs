using ConstructionERP.Application.Common;
using ConstructionERP.Application.Parties;
using ConstructionERP.Application.Projects;
using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Parties;

namespace ConstructionERP.Application.Finance;

/// <summary>
/// Financial onboarding use cases: bringing pre-existing supplier, customer and account
/// positions into the append-only ledger as explicit opening entries (ADR-010).
/// </summary>
public sealed class FinancialOpeningEntryService(
    IFinancialOpeningEntryRepository openingEntries,
    IPartyRepository parties,
    IProjectRepository projects,
    IFinancialAccountRepository accounts,
    TimeProvider timeProvider)
{
    public Task<PagedResult<FinancialOpeningEntryResponse>> SearchAsync(
        FinancialOpeningEntryListQuery query,
        CancellationToken cancellationToken = default) =>
        openingEntries.SearchAsync(
            new FinancialOpeningEntrySearchCriteria(
                query.Search,
                query.Type,
                query.PartyId,
                query.FinancialAccountId,
                query.ProjectId,
                query.Status,
                query.FromDate,
                query.ToDate,
                Pagination.From(query.Page, query.PageSize)),
            cancellationToken);

    public async Task<OperationResult<FinancialOpeningEntryResponse>> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var entry = await openingEntries.FindResponseAsync(id, cancellationToken);

        return entry is null
            ? OperationResult.Failure<FinancialOpeningEntryResponse>(NotFound(id))
            : OperationResult.Success(entry);
    }

    /// <summary>
    /// Derived settlement figures for a party opening. Account balance openings are not
    /// settlement targets, so they are refused rather than answered with zeroes that would
    /// imply they could be settled.
    /// </summary>
    public async Task<OperationResult<OpeningEntrySettlementSummary>> GetSettlementSummaryAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var entry = await openingEntries.FindAsync(id, cancellationToken);

        if (entry is null)
        {
            return OperationResult.Failure<OpeningEntrySettlementSummary>(NotFound(id));
        }

        if (entry.Type == FinancialOpeningEntryType.FinancialAccountBalance)
        {
            return OperationResult.Failure<OpeningEntrySettlementSummary>(OperationError.Invalid(
                "id",
                "A financial account balance opening is not a settlement target. It has no "
                + "payments or collections; read the account summary instead."));
        }

        var summary = await openingEntries.GetSettlementSummaryAsync(id, cancellationToken);

        return summary is null
            ? OperationResult.Failure<OpeningEntrySettlementSummary>(NotFound(id))
            : OperationResult.Success(summary);
    }

    public async Task<OperationResult<FinancialOpeningEntryResponse>> CreateAsync(
        FinancialOpeningEntryWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var error = await ValidateReferencesAsync(request, cancellationToken);

        if (error is not null)
        {
            return OperationResult.Failure<FinancialOpeningEntryResponse>(error);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var id = Guid.CreateVersion7();
        var openingNumber = FinancialOpeningEntry.GenerateOpeningNumber(now, id);

        if (await openingEntries.OpeningNumberExistsAsync(openingNumber, cancellationToken))
        {
            return Conflict("The generated opening number is already in use.");
        }

        openingEntries.Add(FinancialOpeningEntry.CreateDraft(id, Details(request), openingNumber, now));
        await openingEntries.SaveChangesAsync(cancellationToken);

        return OperationResult.Success((await openingEntries.FindResponseAsync(id, cancellationToken))!);
    }

    public async Task<OperationResult<FinancialOpeningEntryResponse>> UpdateAsync(
        Guid id,
        FinancialOpeningEntryWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var entry = await openingEntries.FindAsync(id, cancellationToken);

        if (entry is null)
        {
            return OperationResult.Failure<FinancialOpeningEntryResponse>(NotFound(id));
        }

        if (entry.Status != FinancialOpeningEntryStatus.Draft)
        {
            return Conflict("Only a draft opening entry can be modified.");
        }

        var error = await ValidateReferencesAsync(request, cancellationToken);

        if (error is not null)
        {
            return OperationResult.Failure<FinancialOpeningEntryResponse>(error);
        }

        entry.Update(Details(request), timeProvider.GetUtcNow().UtcDateTime);
        await openingEntries.SaveChangesAsync(cancellationToken);

        return OperationResult.Success((await openingEntries.FindResponseAsync(id, cancellationToken))!);
    }

    public async Task<OperationResult<FinancialOpeningEntryResponse>> PostAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var entry = await openingEntries.FindAsync(id, cancellationToken);

        if (entry is null)
        {
            return OperationResult.Failure<FinancialOpeningEntryResponse>(NotFound(id));
        }

        if (entry.Status != FinancialOpeningEntryStatus.Draft)
        {
            return Conflict("Only a draft opening entry can be posted.");
        }

        // The target may have been archived, or its role or currency changed, since the draft
        // was written. Posting is what creates the financial effect, so it is re-checked here.
        var error = await ValidateReferencesAsync(ToRequest(entry), cancellationToken);

        if (error is not null)
        {
            return OperationResult.Failure<FinancialOpeningEntryResponse>(error);
        }

        if (entry.Type == FinancialOpeningEntryType.FinancialAccountBalance
            && await openingEntries.ActiveAccountOpeningExistsAsync(
                entry.FinancialAccountId!.Value, entry.Currency, entry.Id, cancellationToken))
        {
            return ActiveAccountOpeningConflict();
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        entry.Post(now);

        try
        {
            await openingEntries.SavePostAsync(
                entry, FinancialMovement.ForPostedOpeningEntry(entry, now), cancellationToken);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(exception.Message);
        }

        return OperationResult.Success((await openingEntries.FindResponseAsync(id, cancellationToken))!);
    }

    public async Task<OperationResult<FinancialOpeningEntryResponse>> ReverseAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var entry = await openingEntries.FindAsync(id, cancellationToken);

        if (entry is null)
        {
            return OperationResult.Failure<FinancialOpeningEntryResponse>(NotFound(id));
        }

        if (entry.Status == FinancialOpeningEntryStatus.Draft)
        {
            return Conflict("A draft opening entry cannot be reversed.");
        }

        if (entry.Status == FinancialOpeningEntryStatus.Reversed)
        {
            return Conflict("This opening entry has already been reversed.");
        }

        if (entry.ReversalOfOpeningEntryId is not null)
        {
            return Conflict("A reversal counter-record cannot itself be reversed.");
        }

        // Reversing an opening that has already been partly settled would leave those payments
        // or collections pointing at a position that no longer exists. The same rule runs again
        // inside SaveReversalAsync under the row lock; this is the fast, well-worded path.
        // Draft settlements have no financial effect and never block.
        if (await openingEntries.HasActivePostedSettlementsAsync(entry.Id, cancellationToken))
        {
            return Conflict(entry.Type == FinancialOpeningEntryType.SupplierPayable
                ? "This opening entry has active posted payments. Reverse those payments first; "
                  + "drafts do not block reversal."
                : "This opening entry has active posted collections. Reverse those collections "
                  + "first; drafts do not block reversal.");
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var reversalId = Guid.CreateVersion7();
        var openingNumber = FinancialOpeningEntry.GenerateOpeningNumber(now, reversalId);

        if (await openingEntries.OpeningNumberExistsAsync(openingNumber, cancellationToken))
        {
            return Conflict("The generated opening number is already in use.");
        }

        entry.MarkReversed(now);
        var reversal = FinancialOpeningEntry.CreateReversal(reversalId, entry, openingNumber, now);

        try
        {
            await openingEntries.SaveReversalAsync(
                entry,
                reversal,
                FinancialMovement.ForReversedOpeningEntry(entry, reversal, now),
                cancellationToken);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(exception.Message);
        }

        return OperationResult.Success((await openingEntries.FindResponseAsync(id, cancellationToken))!);
    }

    private async Task<OperationError?> ValidateReferencesAsync(
        FinancialOpeningEntryWriteRequest request,
        CancellationToken cancellationToken)
    {
        return request.Type switch
        {
            FinancialOpeningEntryType.SupplierPayable => await ValidatePartyOpeningAsync(
                request, "supplierPartyId", cancellationToken),

            FinancialOpeningEntryType.CustomerReceivable => await ValidatePartyOpeningAsync(
                request, "customerPartyId", cancellationToken),

            FinancialOpeningEntryType.FinancialAccountBalance =>
                await ValidateAccountOpeningAsync(request, cancellationToken),

            _ => OperationError.Invalid("type", "An unknown opening entry type was supplied."),
        };
    }

    private async Task<OperationError?> ValidatePartyOpeningAsync(
        FinancialOpeningEntryWriteRequest request,
        string field,
        CancellationToken cancellationToken)
    {
        if (request.PartyId is not { } partyId)
        {
            return OperationError.Invalid(field, "A party is required for this opening type.");
        }

        var party = await parties.FindAsync(partyId, cancellationToken);

        if (party is null)
        {
            return OperationError.Invalid(field, "The selected party does not exist.");
        }

        if (!party.IsAssignable)
        {
            return OperationError.Invalid(field, "The selected party is archived.");
        }

        if (request.Type == FinancialOpeningEntryType.SupplierPayable
            && !party.HasRole(PartyRole.Supplier) && !party.HasRole(PartyRole.Subcontractor))
        {
            return OperationError.Invalid(
                field, "The selected party must have the Supplier or Subcontractor role.");
        }

        if (request.Type == FinancialOpeningEntryType.CustomerReceivable
            && !party.HasRole(PartyRole.Customer))
        {
            return OperationError.Invalid(field, "The selected party must have the Customer role.");
        }

        if (request.ProjectId is not { } projectId)
        {
            return null;
        }

        var project = await projects.FindAsync(projectId, cancellationToken);

        if (project is null)
        {
            return OperationError.Invalid("projectId", "The selected project does not exist.");
        }

        return project.IsArchived
            ? OperationError.Invalid("projectId", "The selected project is archived.")
            : null;
    }

    private async Task<OperationError?> ValidateAccountOpeningAsync(
        FinancialOpeningEntryWriteRequest request,
        CancellationToken cancellationToken)
    {
        if (request.FinancialAccountId is not { } accountId)
        {
            return OperationError.Invalid(
                "financialAccountId", "A financial account is required for this opening type.");
        }

        var account = await accounts.FindAsync(accountId, cancellationToken);

        if (account is null)
        {
            return OperationError.Invalid(
                "financialAccountId", "The selected financial account does not exist.");
        }

        if (!account.IsAssignable)
        {
            return OperationError.Invalid(
                "financialAccountId", "The selected financial account is archived.");
        }

        var currency = request.Currency ?? Currencies.Try;

        return string.Equals(account.Currency, currency.Trim(), StringComparison.OrdinalIgnoreCase)
            ? null
            : OperationError.Invalid(
                "currency",
                $"The opening currency must match the financial account currency ({account.Currency}).");
    }

    private static FinancialOpeningEntryDetails Details(FinancialOpeningEntryWriteRequest request) =>
        new(
            request.Type!.Value,
            request.PartyId,
            request.FinancialAccountId,
            request.ProjectId,
            request.OpeningDate!.Value,
            request.Description,
            request.Amount!.Value,
            request.Currency);

    private static FinancialOpeningEntryWriteRequest ToRequest(FinancialOpeningEntry entry) =>
        new(
            entry.Type,
            entry.PartyId,
            entry.FinancialAccountId,
            entry.ProjectId,
            entry.OpeningDate,
            entry.Description,
            entry.Amount,
            entry.Currency);

    private static OperationError NotFound(Guid id) =>
        OperationError.NotFound($"No financial opening entry exists with identifier {id}.");

    private static OperationResult<FinancialOpeningEntryResponse> Conflict(string detail) =>
        OperationResult.Failure<FinancialOpeningEntryResponse>(
            OperationError.Conflict("Opening entry operation conflict.", detail));

    private static OperationResult<FinancialOpeningEntryResponse> ActiveAccountOpeningConflict() =>
        Conflict(
            "This financial account already has an active posted opening balance in this currency. "
            + "Reverse the existing opening before posting a new one.");
}
