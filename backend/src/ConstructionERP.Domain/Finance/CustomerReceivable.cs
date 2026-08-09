using ConstructionERP.Domain.Common;

namespace ConstructionERP.Domain.Finance;

/// <summary>An operational amount owed by a customer; it is not a tax invoice.</summary>
public sealed class CustomerReceivable
{
    public const int ReceivableNumberMaxLength = 40;
    public const int DescriptionMaxLength = 500;
    public const int CurrencyMaxLength = Currencies.CodeMaxLength;

    private CustomerReceivable() { ReceivableNumber = Description = Currency = string.Empty; }

    private CustomerReceivable(Guid id, string number, CustomerReceivableDetails details,
        ReceivableStatus status, Guid? reversalOfReceivableId, DateTime utcNow, DateTime? postedAtUtc,
        CustomerReceivableSourceType sourceType = CustomerReceivableSourceType.Manual,
        Guid? sourceDocumentId = null)
    {
        Id = id;
        ReceivableNumber = TextField.Required(number, ReceivableNumberMaxLength, "Receivable number");
        Status = status;
        ReversalOfReceivableId = reversalOfReceivableId;
        CreatedAtUtc = UpdatedAtUtc = utcNow;
        PostedAtUtc = postedAtUtc;
        SourceType = sourceType;
        SourceDocumentId = sourceDocumentId;
        Description = Currency = string.Empty;
        Apply(details);
    }

    public Guid Id { get; private set; }
    public string ReceivableNumber { get; private set; }
    public Guid CustomerPartyId { get; private set; }
    public Guid? ProjectId { get; private set; }
    public DateOnly ReceivableDate { get; private set; }
    public DateOnly? DueDate { get; private set; }
    public string Description { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; }
    public ReceivableStatus Status { get; private set; }
    public Guid? ReversalOfReceivableId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public DateTime? PostedAtUtc { get; private set; }
    public DateTime? ReversedAtUtc { get; private set; }
    public CustomerReceivableSourceType SourceType { get; private set; }
    public Guid? SourceDocumentId { get; private set; }

    /// <summary>
    /// A receivable a <c>MaterialSale</c> generated. Ordinary Finance receivable edit and
    /// reversal workflows reject it; only the owning sale's own reversal may correct it,
    /// mirroring <c>Expense.IsInventoryOwned</c> for purchase-receipt expenses.
    /// </summary>
    public bool IsInventoryOwned => SourceType is CustomerReceivableSourceType.MaterialSale
        or CustomerReceivableSourceType.MaterialSaleReversal;

    public static CustomerReceivable CreateDraft(Guid id, CustomerReceivableDetails details,
        string number, DateTime utcNow) => new(id, number, details, ReceivableStatus.Draft, null, utcNow, null);

    public static CustomerReceivable CreateReversal(Guid id, CustomerReceivable original,
        string number, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(original);
        if (original.Status != ReceivableStatus.Reversed)
            throw new DomainRuleViolationException("A reversal requires a reversed receivable.");
        var text = $"Reversal of {original.ReceivableNumber}: {original.Description}";
        if (text.Length > DescriptionMaxLength) text = text[..DescriptionMaxLength];
        return new CustomerReceivable(id, number,
            new CustomerReceivableDetails(original.CustomerPartyId, original.ProjectId,
                original.ReceivableDate, original.DueDate, text, original.Amount, original.Currency),
            ReceivableStatus.Posted, original.Id, utcNow, utcNow,
            original.IsInventoryOwned
                ? CustomerReceivableSourceType.MaterialSaleReversal
                : CustomerReceivableSourceType.Manual,
            original.SourceDocumentId);
    }

    /// <summary>
    /// Builds an already-posted receivable for a posted <c>MaterialSale</c>. The sale, not this
    /// method's caller, decides the amount and description; this mirrors
    /// <see cref="Expense.CreatePostedPurchaseReceipt"/> exactly.
    /// </summary>
    public static CustomerReceivable CreatePostedMaterialSale(
        Guid id,
        Guid materialSaleId,
        Guid customerPartyId,
        Guid? projectId,
        DateOnly saleDate,
        decimal amount,
        string saleNumber,
        DateTime utcNow)
    {
        if (materialSaleId == Guid.Empty)
        {
            throw new DomainRuleViolationException("Material sale identifier is required.");
        }

        var details = new CustomerReceivableDetails(
            customerPartyId, projectId, saleDate, null, $"Malzeme satışı {saleNumber}", amount, Currencies.Try);

        return new CustomerReceivable(
            id, GenerateReceivableNumber(utcNow, id), details, ReceivableStatus.Posted, null, utcNow, utcNow,
            CustomerReceivableSourceType.MaterialSale, materialSaleId);
    }

    public void Update(CustomerReceivableDetails details, DateTime utcNow)
    { EnsureDraft(); Apply(details); UpdatedAtUtc = utcNow; }

    public void Post(DateTime utcNow)
    { EnsureDraft(); Status = ReceivableStatus.Posted; PostedAtUtc = UpdatedAtUtc = utcNow; }

    public void MarkReversed(DateTime utcNow)
    {
        if (Status == ReceivableStatus.Draft)
            throw new DomainRuleViolationException("A draft receivable cannot be reversed.");
        if (Status == ReceivableStatus.Reversed)
            throw new DomainRuleViolationException("This receivable has already been reversed.");
        if (ReversalOfReceivableId is not null)
            throw new DomainRuleViolationException("A reversal counter-record cannot itself be reversed.");
        Status = ReceivableStatus.Reversed; ReversedAtUtc = UpdatedAtUtc = utcNow;
    }

    public static string GenerateReceivableNumber(DateTime utcNow, Guid id) =>
        $"REC-{utcNow:yyyyMMdd}-{id.ToString("N")[^12..].ToUpperInvariant()}";

    private void Apply(CustomerReceivableDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        if (details.CustomerPartyId == Guid.Empty) throw new DomainRuleViolationException("Customer is required.");
        if (details.ProjectId == Guid.Empty) throw new DomainRuleViolationException("Project must be a valid identifier.");
        if (details.DueDate < details.ReceivableDate)
            throw new DomainRuleViolationException("Due date cannot be earlier than receivable date.");
        var money = new Money(details.Amount, details.Currency ?? Currencies.Try);
        CustomerPartyId = details.CustomerPartyId; ProjectId = details.ProjectId;
        ReceivableDate = details.ReceivableDate; DueDate = details.DueDate;
        Description = TextField.Required(details.Description, DescriptionMaxLength, "Description");
        Amount = money.Amount; Currency = money.Currency;
    }

    private void EnsureDraft()
    {
        if (Status != ReceivableStatus.Draft)
            throw new DomainRuleViolationException("Only a draft receivable can be modified.");
    }
}

public sealed record CustomerReceivableDetails(Guid CustomerPartyId, Guid? ProjectId,
    DateOnly ReceivableDate, DateOnly? DueDate, string? Description, decimal Amount,
    string? Currency = Currencies.Try);
