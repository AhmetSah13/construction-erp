using ConstructionERP.Domain.Common;

namespace ConstructionERP.Domain.Finance;

/// <summary>
/// A financial position the company already held before it began using this application,
/// brought into the append-only operational ledger as an explicit, auditable entry.
/// </summary>
/// <remarks>
/// <para>
/// Opening balances are never written by mutating a balance column on Party, Project or
/// FinancialAccount — there is no such column (ADR-007, ADR-010). Posting an opening entry
/// appends exactly one authoritative <see cref="FinancialMovement"/>; correcting one uses an
/// explicit reversal that appends exactly one equal and opposite movement.
/// </para>
/// <para>
/// Lifecycle: Draft → Posted → Reversed. Posted rows are immutable and are never hard-deleted.
/// </para>
/// </remarks>
public sealed class FinancialOpeningEntry
{
    public const int OpeningNumberMaxLength = 40;
    public const int DescriptionMaxLength = 500;
    public const int CurrencyMaxLength = Currencies.CodeMaxLength;

    /// <summary>Materialisation constructor for Entity Framework Core only.</summary>
    private FinancialOpeningEntry()
    {
        OpeningNumber = string.Empty;
        Description = string.Empty;
        Currency = string.Empty;
    }

    private FinancialOpeningEntry(
        Guid id,
        string openingNumber,
        FinancialOpeningEntryDetails details,
        FinancialOpeningEntryStatus status,
        Guid? reversalOfOpeningEntryId,
        DateTime utcNow,
        DateTime? postedAtUtc)
    {
        Id = id;
        OpeningNumber = TextField.Required(openingNumber, OpeningNumberMaxLength, "Opening number");
        Status = status;
        ReversalOfOpeningEntryId = reversalOfOpeningEntryId;
        CreatedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
        PostedAtUtc = postedAtUtc;
        Description = string.Empty;
        Currency = string.Empty;

        Apply(details);
    }

    public Guid Id { get; private set; }

    public string OpeningNumber { get; private set; }

    public FinancialOpeningEntryType Type { get; private set; }

    /// <summary>The supplier or customer, for party openings. Null for account openings.</summary>
    public Guid? PartyId { get; private set; }

    /// <summary>The cash or bank account, for account openings. Null for party openings.</summary>
    public Guid? FinancialAccountId { get; private set; }

    /// <summary>Optional attribution for party openings. Always null for account openings.</summary>
    public Guid? ProjectId { get; private set; }

    public DateOnly OpeningDate { get; private set; }

    public string Description { get; private set; }

    /// <summary>
    /// Exact amount. Positive for party openings; signed for account openings, because a bank
    /// account may begin with an overdraft or a negative operational position.
    /// </summary>
    public decimal Amount { get; private set; }

    public string Currency { get; private set; }

    public FinancialOpeningEntryStatus Status { get; private set; }

    /// <summary>
    /// When this row is a reversal counter-record, the identifier of the entry it offsets.
    /// </summary>
    public Guid? ReversalOfOpeningEntryId { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public DateTime? PostedAtUtc { get; private set; }

    public DateTime? ReversedAtUtc { get; private set; }

    /// <summary>
    /// Whether this row currently holds an opening position: posted, not reversed, and not
    /// itself a counter-record. Draft entries never count.
    /// </summary>
    public bool IsActivePostedOpening =>
        Status == FinancialOpeningEntryStatus.Posted && ReversalOfOpeningEntryId is null;

    public static FinancialOpeningEntry CreateDraft(
        Guid id,
        FinancialOpeningEntryDetails details,
        string openingNumber,
        DateTime utcNow) =>
        new(id, openingNumber, details, FinancialOpeningEntryStatus.Draft, null, utcNow, null);

    /// <summary>
    /// Builds the immutable counter-record for a posted opening entry. The original must
    /// already have been marked reversed by the caller in the same unit of work.
    /// </summary>
    /// <remarks>
    /// The counter-record keeps the original <see cref="Amount"/> unchanged, exactly as expense,
    /// payment, receivable and collection reversals do. The opposite financial effect lives in
    /// the reversal movement, not in a negated amount on the record.
    /// </remarks>
    public static FinancialOpeningEntry CreateReversal(
        Guid id,
        FinancialOpeningEntry original,
        string openingNumber,
        DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(original);

        if (original.Status != FinancialOpeningEntryStatus.Reversed)
        {
            throw new DomainRuleViolationException(
                "A reversal can only be created for an opening entry that has been marked reversed.");
        }

        var prefix = $"Reversal of {original.OpeningNumber}: ";
        var remaining = Math.Max(DescriptionMaxLength - prefix.Length, 0);
        var description = original.Description.Length <= remaining
            ? original.Description
            : original.Description[..remaining];

        var details = new FinancialOpeningEntryDetails(
            original.Type,
            original.PartyId,
            original.FinancialAccountId,
            original.ProjectId,
            original.OpeningDate,
            prefix + description,
            original.Amount,
            original.Currency);

        return new FinancialOpeningEntry(
            id,
            openingNumber,
            details,
            FinancialOpeningEntryStatus.Posted,
            original.Id,
            utcNow,
            utcNow);
    }

    public void Update(FinancialOpeningEntryDetails details, DateTime utcNow)
    {
        EnsureDraft();

        Apply(details);

        UpdatedAtUtc = utcNow;
    }

    public void Post(DateTime utcNow)
    {
        EnsureDraft();

        Status = FinancialOpeningEntryStatus.Posted;
        PostedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Marks this posted entry as reversed. The counter-record and the opposite movement are
    /// created separately and persisted in the same transaction.
    /// </summary>
    public void MarkReversed(DateTime utcNow)
    {
        if (Status == FinancialOpeningEntryStatus.Draft)
        {
            throw new DomainRuleViolationException("A draft opening entry cannot be reversed.");
        }

        if (Status == FinancialOpeningEntryStatus.Reversed)
        {
            throw new DomainRuleViolationException("This opening entry has already been reversed.");
        }

        if (ReversalOfOpeningEntryId is not null)
        {
            throw new DomainRuleViolationException(
                "A reversal counter-record cannot itself be reversed.");
        }

        Status = FinancialOpeningEntryStatus.Reversed;
        ReversedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Builds a stable, unique opening number from the clock and the entity identifier.
    /// </summary>
    /// <remarks>
    /// The trailing fragment is taken from the end of the Guid: version-7 Guids share a
    /// millisecond timestamp in their high bits, so leading hex digits collide within a tick.
    /// </remarks>
    public static string GenerateOpeningNumber(DateTime utcNow, Guid id) =>
        $"OPN-{utcNow:yyyyMMdd}-{id.ToString("N")[^12..].ToUpperInvariant()}";

    private void Apply(FinancialOpeningEntryDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);

        if (!Enum.IsDefined(details.Type))
        {
            throw new DomainRuleViolationException("An unknown opening entry type was supplied.");
        }

        if (details.PartyId == Guid.Empty || details.FinancialAccountId == Guid.Empty
            || details.ProjectId == Guid.Empty)
        {
            throw new DomainRuleViolationException(
                "A referenced record, when provided, must be a valid identifier.");
        }

        var currency = Currencies.Normalize(details.Currency ?? Currencies.Try);

        if (decimal.Round(details.Amount, Money.AmountScale) != details.Amount)
        {
            throw new DomainRuleViolationException(
                $"Amount must have at most {Money.AmountScale} decimal places.");
        }

        switch (details.Type)
        {
            case FinancialOpeningEntryType.SupplierPayable:
            case FinancialOpeningEntryType.CustomerReceivable:
                ApplyPartyOpening(details);
                break;

            case FinancialOpeningEntryType.FinancialAccountBalance:
                ApplyAccountOpening(details);
                break;

            default:
                throw new DomainRuleViolationException("An unknown opening entry type was supplied.");
        }

        Type = details.Type;
        OpeningDate = details.OpeningDate;
        Description = TextField.Required(details.Description, DescriptionMaxLength, "Description");
        Amount = details.Amount;
        Currency = currency;
    }

    private void ApplyPartyOpening(FinancialOpeningEntryDetails details)
    {
        var label = details.Type == FinancialOpeningEntryType.SupplierPayable
            ? "supplier"
            : "customer";

        if (details.PartyId is not { } partyId)
        {
            throw new DomainRuleViolationException(
                $"A {label} opening entry requires a party.");
        }

        if (details.FinancialAccountId is not null)
        {
            throw new DomainRuleViolationException(
                $"A {label} opening entry cannot name a financial account.");
        }

        if (details.Amount <= 0m)
        {
            throw new DomainRuleViolationException(
                $"A {label} opening amount must be greater than zero.");
        }

        PartyId = partyId;
        FinancialAccountId = null;
        ProjectId = details.ProjectId;
    }

    private void ApplyAccountOpening(FinancialOpeningEntryDetails details)
    {
        if (details.FinancialAccountId is not { } accountId)
        {
            throw new DomainRuleViolationException(
                "An account opening entry requires a financial account.");
        }

        if (details.PartyId is not null)
        {
            throw new DomainRuleViolationException(
                "An account opening entry cannot name a party.");
        }

        if (details.ProjectId is not null)
        {
            throw new DomainRuleViolationException(
                "An account opening entry cannot name a project.");
        }

        // Signed on purpose: an account may begin overdrawn. Zero is refused because it would
        // be a movement with no financial effect.
        if (details.Amount == 0m)
        {
            throw new DomainRuleViolationException("An account opening amount cannot be zero.");
        }

        FinancialAccountId = accountId;
        PartyId = null;
        ProjectId = null;
    }

    private void EnsureDraft()
    {
        if (Status != FinancialOpeningEntryStatus.Draft)
        {
            throw new DomainRuleViolationException(
                "Only a draft opening entry can be modified.");
        }
    }
}

/// <summary>The mutable fields of an opening-entry draft, shared by create and update.</summary>
public sealed record FinancialOpeningEntryDetails(
    FinancialOpeningEntryType Type,
    Guid? PartyId,
    Guid? FinancialAccountId,
    Guid? ProjectId,
    DateOnly OpeningDate,
    string? Description,
    decimal Amount,
    string? Currency = Currencies.Try);
