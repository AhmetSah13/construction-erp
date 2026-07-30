using ConstructionERP.Domain.Common;

namespace ConstructionERP.Domain.Finance;

/// <summary>Money received into a financial account against a customer receivable.</summary>
#pragma warning disable CA1711 // Product language requires the aggregate name CustomerCollection.
public sealed class CustomerCollection
{
    public const int CollectionNumberMaxLength = 40;
    public const int DescriptionMaxLength = 500;
    public const int CurrencyMaxLength = Currencies.CodeMaxLength;
    private CustomerCollection() { CollectionNumber = Currency = string.Empty; }
    private CustomerCollection(Guid id, string number, CustomerCollectionDetails details,
        CollectionStatus status, Guid? reversalOfCollectionId, DateTime utcNow, DateTime? postedAtUtc)
    {
        Id = id; CollectionNumber = TextField.Required(number, CollectionNumberMaxLength, "Collection number");
        Status = status; ReversalOfCollectionId = reversalOfCollectionId;
        CreatedAtUtc = UpdatedAtUtc = utcNow; PostedAtUtc = postedAtUtc; Currency = string.Empty;
        Apply(details);
    }
    public Guid Id { get; private set; }
    public string CollectionNumber { get; private set; }
    public Guid CustomerReceivableId { get; private set; }
    public Guid CustomerPartyId { get; private set; }
    public Guid FinancialAccountId { get; private set; }
    public DateOnly CollectionDate { get; private set; }
    public string? Description { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; }
    public CollectionStatus Status { get; private set; }
    public Guid? ReversalOfCollectionId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public DateTime? PostedAtUtc { get; private set; }
    public DateTime? ReversedAtUtc { get; private set; }

    public static CustomerCollection CreateDraft(Guid id, CustomerCollectionDetails details,
        string number, DateTime utcNow) => new(id, number, details, CollectionStatus.Draft, null, utcNow, null);
    public static CustomerCollection CreateReversal(Guid id, CustomerCollection original,
        string number, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(original);
        if (original.Status != CollectionStatus.Reversed)
            throw new DomainRuleViolationException("A reversal requires a reversed collection.");
        var text = $"Reversal of {original.CollectionNumber}" +
            (original.Description is null ? string.Empty : $": {original.Description}");
        if (text.Length > DescriptionMaxLength) text = text[..DescriptionMaxLength];
        return new CustomerCollection(id, number,
            new CustomerCollectionDetails(original.CustomerReceivableId, original.CustomerPartyId,
                original.FinancialAccountId, original.CollectionDate, text, original.Amount, original.Currency),
            CollectionStatus.Posted, original.Id, utcNow, utcNow);
    }
    public void Update(CustomerCollectionDetails details, DateTime utcNow)
    { EnsureDraft(); Apply(details); UpdatedAtUtc = utcNow; }
    public void Post(DateTime utcNow)
    { EnsureDraft(); Status = CollectionStatus.Posted; PostedAtUtc = UpdatedAtUtc = utcNow; }
    public void MarkReversed(DateTime utcNow)
    {
        if (Status == CollectionStatus.Draft) throw new DomainRuleViolationException("A draft collection cannot be reversed.");
        if (Status == CollectionStatus.Reversed) throw new DomainRuleViolationException("This collection has already been reversed.");
        if (ReversalOfCollectionId is not null) throw new DomainRuleViolationException("A reversal counter-record cannot itself be reversed.");
        Status = CollectionStatus.Reversed; ReversedAtUtc = UpdatedAtUtc = utcNow;
    }
    public static string GenerateCollectionNumber(DateTime utcNow, Guid id) =>
        $"COL-{utcNow:yyyyMMdd}-{id.ToString("N")[^12..].ToUpperInvariant()}";
    private void Apply(CustomerCollectionDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        if (details.CustomerReceivableId == Guid.Empty) throw new DomainRuleViolationException("Receivable is required.");
        if (details.CustomerPartyId == Guid.Empty) throw new DomainRuleViolationException("Customer is required.");
        if (details.FinancialAccountId == Guid.Empty) throw new DomainRuleViolationException("Financial account is required.");
        var money = new Money(details.Amount, details.Currency ?? Currencies.Try);
        CustomerReceivableId = details.CustomerReceivableId; CustomerPartyId = details.CustomerPartyId;
        FinancialAccountId = details.FinancialAccountId; CollectionDate = details.CollectionDate;
        Description = TextField.Optional(details.Description, DescriptionMaxLength, "Description");
        Amount = money.Amount; Currency = money.Currency;
    }
    private void EnsureDraft()
    {
        if (Status != CollectionStatus.Draft) throw new DomainRuleViolationException("Only a draft collection can be modified.");
    }
}

public sealed record CustomerCollectionDetails(Guid CustomerReceivableId, Guid CustomerPartyId,
    Guid FinancialAccountId, DateOnly CollectionDate, string? Description, decimal Amount,
    string? Currency = Currencies.Try);
#pragma warning restore CA1711
