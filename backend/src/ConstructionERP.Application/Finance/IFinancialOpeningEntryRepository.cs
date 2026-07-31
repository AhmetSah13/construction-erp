using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Finance;

namespace ConstructionERP.Application.Finance;

/// <summary>
/// How the financial-onboarding use cases reach storage.
/// </summary>
/// <remarks>
/// Specific rather than generic (CLAUDE.md rule 7). Posting and reversal are single methods
/// because each has to be one database transaction that changes the lifecycle and appends
/// exactly one movement (CLAUDE.md rule 18).
/// </remarks>
public interface IFinancialOpeningEntryRepository
{
    Task<PagedResult<FinancialOpeningEntryResponse>> SearchAsync(
        FinancialOpeningEntrySearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<FinancialOpeningEntryResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<FinancialOpeningEntry?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    Task<bool> OpeningNumberExistsAsync(
        string openingNumber,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether the account already holds an active posted opening in this currency. Drafts and
    /// reversed entries do not count.
    /// </summary>
    Task<bool> ActiveAccountOpeningExistsAsync(
        Guid financialAccountId,
        string currency,
        Guid? excludingEntryId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Derived settlement figures for a supplier payable or customer receivable opening. Returns
    /// <c>null</c> when the entry does not exist.
    /// </summary>
    Task<OpeningEntrySettlementSummary?> GetSettlementSummaryAsync(
        Guid openingEntryId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Sum of amounts on posted, non-reversal payments or collections settling this opening
    /// entry. Authoritative for the outstanding calculation alongside the opening amount.
    /// </summary>
    Task<decimal> SumPostedSettlementAmountAsync(
        Guid openingEntryId,
        Guid? excludingSettlementId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether posted, non-reversal payments or collections still settle this opening entry.
    /// Draft settlements have no financial effect and are not counted.
    /// </summary>
    Task<bool> HasActivePostedSettlementsAsync(
        Guid openingEntryId,
        CancellationToken cancellationToken = default);

    void Add(FinancialOpeningEntry entry);

    /// <summary>
    /// Commits the lifecycle change and the single opening movement in one transaction. For an
    /// account opening the account row is locked first, so two concurrent posts cannot both
    /// create an active opening.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The entry can no longer be posted, or the account already holds an active opening.
    /// </exception>
    Task SavePostAsync(
        FinancialOpeningEntry entry,
        FinancialMovement movement,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Commits the counter-record, the single opposite movement and the reversed original in
    /// one transaction, after re-checking the original under a row lock.
    /// </summary>
    /// <exception cref="InvalidOperationException">The original can no longer be reversed.</exception>
    Task SaveReversalAsync(
        FinancialOpeningEntry original,
        FinancialOpeningEntry reversal,
        FinancialMovement movement,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

public sealed record FinancialOpeningEntrySearchCriteria(
    string? Search,
    FinancialOpeningEntryType? Type,
    Guid? PartyId,
    Guid? FinancialAccountId,
    Guid? ProjectId,
    FinancialOpeningEntryStatus? Status,
    DateOnly? FromDate,
    DateOnly? ToDate,
    Pagination Pagination);
