using ConstructionERP.Domain.Common;

namespace ConstructionERP.Domain.Finance;

/// <summary>
/// A cost or liability incurred by the company, optionally attributed to a project.
/// </summary>
/// <remarks>
/// <para>
/// An expense is not a payment. Posting records the liability; settling it with cash is a
/// later Finance concern and must not rewrite a posted expense (glossary; assumption A-006).
/// </para>
/// <para>
/// Lifecycle: Draft → Posted → Reversed. Posted rows are never hard-deleted and are never
/// edited; a mistake is corrected by an explicit reversal that creates a second immutable
/// counter-record (CLAUDE.md financial integrity).
/// </para>
/// </remarks>
public sealed class Expense
{
    public const int ExpenseNumberMaxLength = 40;
    public const int DescriptionMaxLength = 500;
    public const int CurrencyMaxLength = Currencies.CodeMaxLength;

    private Expense()
    {
        ExpenseNumber = string.Empty;
        Description = string.Empty;
        Currency = string.Empty;
    }

    private Expense(
        Guid id,
        string expenseNumber,
        ExpenseDetails details,
        ExpenseStatus status,
        Guid? reversalOfExpenseId,
        DateTime utcNow,
        DateTime? postedAtUtc,
        ExpenseSourceType sourceType = ExpenseSourceType.Manual,
        Guid? sourceDocumentId = null)
    {
        Id = id;
        ExpenseNumber = TextField.Required(expenseNumber, ExpenseNumberMaxLength, "Expense number");
        CreatedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
        Status = status;
        ReversalOfExpenseId = reversalOfExpenseId;
        PostedAtUtc = postedAtUtc;
        SourceType = sourceType;
        SourceDocumentId = sourceDocumentId;
        Description = string.Empty;
        Currency = string.Empty;

        Apply(details);
    }

    public Guid Id { get; private set; }

    public string ExpenseNumber { get; private set; }

    public Guid SupplierPartyId { get; private set; }

    public Guid? ProjectId { get; private set; }

    public DateOnly ExpenseDate { get; private set; }

    public string Description { get; private set; }

    public decimal Amount { get; private set; }

    public string Currency { get; private set; }

    public ExpenseStatus Status { get; private set; }

    /// <summary>
    /// When this row is a reversal counter-record, the identifier of the expense it offsets.
    /// </summary>
    public Guid? ReversalOfExpenseId { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public DateTime? PostedAtUtc { get; private set; }

    public DateTime? ReversedAtUtc { get; private set; }

    public ExpenseSourceType SourceType { get; private set; }

    public Guid? SourceDocumentId { get; private set; }

    public bool IsInventoryOwned => SourceType is ExpenseSourceType.PurchaseReceipt
        or ExpenseSourceType.PurchaseReceiptReversal;

    public static Expense CreateDraft(
        ExpenseDetails details,
        string expenseNumber,
        DateTime utcNow) =>
        CreateDraft(Guid.CreateVersion7(), details, expenseNumber, utcNow);

    public static Expense CreateDraft(
        Guid id,
        ExpenseDetails details,
        string expenseNumber,
        DateTime utcNow) =>
        new(id, expenseNumber, details, ExpenseStatus.Draft, null, utcNow, null);

    /// <summary>
    /// Builds the immutable counter-record for a posted expense. The original must already
    /// have been marked reversed by the caller in the same unit of work.
    /// </summary>
    public static Expense CreateReversal(
        Expense original,
        string expenseNumber,
        DateTime utcNow) =>
        CreateReversal(Guid.CreateVersion7(), original, expenseNumber, utcNow);

    public static Expense CreateReversal(
        Guid id,
        Expense original,
        string expenseNumber,
        DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(original);

        if (original.Status != ExpenseStatus.Reversed)
        {
            throw new DomainRuleViolationException(
                "A reversal can only be created for an expense that has been marked reversed.");
        }

        var reversalPrefix = $"Reversal of {original.ExpenseNumber}: ";
        var remaining = DescriptionMaxLength - reversalPrefix.Length;
        var originalDescription = original.Description.Length <= remaining
            ? original.Description
            : original.Description[..Math.Max(remaining, 0)];

        var details = new ExpenseDetails(
            original.SupplierPartyId,
            original.ProjectId,
            original.ExpenseDate,
            reversalPrefix + originalDescription,
            original.Amount,
            original.Currency);

        return new Expense(
            id,
            expenseNumber,
            details,
            ExpenseStatus.Posted,
            original.Id,
            utcNow,
            utcNow,
            original.IsInventoryOwned
                ? ExpenseSourceType.PurchaseReceiptReversal
                : ExpenseSourceType.Manual,
            original.SourceDocumentId);
    }

    public static Expense CreatePostedPurchaseReceipt(
        Guid id,
        Guid goodsReceiptId,
        Guid supplierPartyId,
        DateOnly receiptDate,
        decimal amount,
        string receiptNumber,
        DateTime utcNow)
    {
        if (goodsReceiptId == Guid.Empty)
        {
            throw new DomainRuleViolationException("Goods receipt identifier is required.");
        }

        var details = new ExpenseDetails(
            supplierPartyId,
            null,
            receiptDate,
            $"Mal kabulü {receiptNumber}",
            amount,
            Currencies.Try);

        return new Expense(
            id,
            GenerateExpenseNumber(utcNow, id),
            details,
            ExpenseStatus.Posted,
            null,
            utcNow,
            utcNow,
            ExpenseSourceType.PurchaseReceipt,
            goodsReceiptId);
    }

    public void Update(ExpenseDetails details, DateTime utcNow)
    {
        EnsureDraft();

        Apply(details);

        UpdatedAtUtc = utcNow;
    }

    public void Post(DateTime utcNow)
    {
        EnsureDraft();

        Status = ExpenseStatus.Posted;
        PostedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Marks this posted expense as reversed. The counter-record and opposite movement are
    /// created separately and persisted in the same transaction.
    /// </summary>
    public void MarkReversed(DateTime utcNow)
    {
        if (Status == ExpenseStatus.Draft)
        {
            throw new DomainRuleViolationException("A draft expense cannot be reversed.");
        }

        if (Status == ExpenseStatus.Reversed)
        {
            throw new DomainRuleViolationException("This expense has already been reversed.");
        }

        if (Status != ExpenseStatus.Posted)
        {
            throw new DomainRuleViolationException("Only a posted expense can be reversed.");
        }

        if (ReversalOfExpenseId is not null)
        {
            throw new DomainRuleViolationException(
                "A reversal counter-record cannot itself be reversed.");
        }

        Status = ExpenseStatus.Reversed;
        ReversedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Builds a stable, unique expense number from the clock and the entity identifier.
    /// </summary>
    /// <remarks>
    /// The trailing fragment is taken from the end of the Guid, not the start: version-7 Guids
    /// share a millisecond timestamp in their high bits, so the leading hex digits collide when
    /// two expenses are created in the same tick.
    /// </remarks>
    public static string GenerateExpenseNumber(DateTime utcNow, Guid id)
    {
        var hex = id.ToString("N").ToUpperInvariant();
        return $"EXP-{utcNow:yyyyMMdd}-{hex[^12..]}";
    }

    private void Apply(ExpenseDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);

        if (details.SupplierPartyId == Guid.Empty)
        {
            throw new DomainRuleViolationException("Supplier is required.");
        }

        if (details.ProjectId == Guid.Empty)
        {
            throw new DomainRuleViolationException("Project, when provided, must be a valid identifier.");
        }

        var money = new Money(details.Amount, details.Currency ?? Currencies.Try);

        SupplierPartyId = details.SupplierPartyId;
        ProjectId = details.ProjectId;
        ExpenseDate = details.ExpenseDate;
        Description = TextField.Required(details.Description, DescriptionMaxLength, "Description");
        Amount = money.Amount;
        Currency = money.Currency;
    }

    private void EnsureDraft()
    {
        if (Status != ExpenseStatus.Draft)
        {
            throw new DomainRuleViolationException(
                "Only a draft expense can be modified.");
        }
    }
}

/// <summary>The mutable fields of an expense draft, shared by create and update.</summary>
public sealed record ExpenseDetails(
    Guid SupplierPartyId,
    Guid? ProjectId,
    DateOnly ExpenseDate,
    string? Description,
    decimal Amount,
    string? Currency = Currencies.Try);
