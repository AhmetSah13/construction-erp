using ConstructionERP.Domain.Common;

namespace ConstructionERP.Domain.Finance;

/// <summary>
/// Money leaving a cash or bank account to settle all or part of a posted supplier expense.
/// </summary>
/// <remarks>
/// A payment is not an expense. It settles liability already recorded by a posted expense
/// (ADR-007; assumption A-006). Posted payments are immutable; mistakes are corrected by an
/// explicit reversal counter-record.
/// </remarks>
public sealed class SupplierPayment
{
    public const int PaymentNumberMaxLength = 40;
    public const int DescriptionMaxLength = 500;
    public const int CurrencyMaxLength = Currencies.CodeMaxLength;

    private SupplierPayment()
    {
        PaymentNumber = string.Empty;
        Currency = string.Empty;
    }

    private SupplierPayment(
        Guid id,
        string paymentNumber,
        SupplierPaymentDetails details,
        PaymentStatus status,
        Guid? reversalOfPaymentId,
        DateTime utcNow,
        DateTime? postedAtUtc)
    {
        Id = id;
        PaymentNumber = TextField.Required(paymentNumber, PaymentNumberMaxLength, "Payment number");
        CreatedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
        Status = status;
        ReversalOfPaymentId = reversalOfPaymentId;
        PostedAtUtc = postedAtUtc;
        Currency = string.Empty;

        Apply(details);
    }

    public Guid Id { get; private set; }

    public string PaymentNumber { get; private set; }

    public Guid ExpenseId { get; private set; }

    public Guid SupplierPartyId { get; private set; }

    public Guid FinancialAccountId { get; private set; }

    public DateOnly PaymentDate { get; private set; }

    public string? Description { get; private set; }

    public decimal Amount { get; private set; }

    public string Currency { get; private set; }

    public PaymentStatus Status { get; private set; }

    public Guid? ReversalOfPaymentId { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public DateTime? PostedAtUtc { get; private set; }

    public DateTime? ReversedAtUtc { get; private set; }

    public static SupplierPayment CreateDraft(
        Guid id,
        SupplierPaymentDetails details,
        string paymentNumber,
        DateTime utcNow) =>
        new(id, paymentNumber, details, PaymentStatus.Draft, null, utcNow, null);

    public static SupplierPayment CreateReversal(
        Guid id,
        SupplierPayment original,
        string paymentNumber,
        DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(original);

        if (original.Status != PaymentStatus.Reversed)
        {
            throw new DomainRuleViolationException(
                "A reversal can only be created for a payment that has been marked reversed.");
        }

        var prefix = $"Reversal of {original.PaymentNumber}";
        var description = original.Description is null
            ? prefix
            : Truncate($"{prefix}: {original.Description}", DescriptionMaxLength);

        var details = new SupplierPaymentDetails(
            original.ExpenseId,
            original.SupplierPartyId,
            original.FinancialAccountId,
            original.PaymentDate,
            description,
            original.Amount,
            original.Currency);

        return new SupplierPayment(
            id,
            paymentNumber,
            details,
            PaymentStatus.Posted,
            original.Id,
            utcNow,
            utcNow);
    }

    public void Update(SupplierPaymentDetails details, DateTime utcNow)
    {
        EnsureDraft();
        Apply(details);
        UpdatedAtUtc = utcNow;
    }

    public void Post(DateTime utcNow)
    {
        EnsureDraft();
        Status = PaymentStatus.Posted;
        PostedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
    }

    public void MarkReversed(DateTime utcNow)
    {
        if (Status == PaymentStatus.Draft)
        {
            throw new DomainRuleViolationException("A draft payment cannot be reversed.");
        }

        if (Status == PaymentStatus.Reversed)
        {
            throw new DomainRuleViolationException("This payment has already been reversed.");
        }

        if (Status != PaymentStatus.Posted)
        {
            throw new DomainRuleViolationException("Only a posted payment can be reversed.");
        }

        if (ReversalOfPaymentId is not null)
        {
            throw new DomainRuleViolationException(
                "A reversal counter-record cannot itself be reversed.");
        }

        Status = PaymentStatus.Reversed;
        ReversedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
    }

    public static string GeneratePaymentNumber(DateTime utcNow, Guid id)
    {
        var hex = id.ToString("N").ToUpperInvariant();
        return $"PAY-{utcNow:yyyyMMdd}-{hex[^12..]}";
    }

    private void Apply(SupplierPaymentDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);

        if (details.ExpenseId == Guid.Empty)
        {
            throw new DomainRuleViolationException("Expense is required.");
        }

        if (details.SupplierPartyId == Guid.Empty)
        {
            throw new DomainRuleViolationException("Supplier is required.");
        }

        if (details.FinancialAccountId == Guid.Empty)
        {
            throw new DomainRuleViolationException("Financial account is required.");
        }

        var money = new Money(details.Amount, details.Currency ?? Currencies.Try);

        ExpenseId = details.ExpenseId;
        SupplierPartyId = details.SupplierPartyId;
        FinancialAccountId = details.FinancialAccountId;
        PaymentDate = details.PaymentDate;
        Description = TextField.Optional(details.Description, DescriptionMaxLength, "Description");
        Amount = money.Amount;
        Currency = money.Currency;
    }

    private void EnsureDraft()
    {
        if (Status != PaymentStatus.Draft)
        {
            throw new DomainRuleViolationException("Only a draft payment can be modified.");
        }
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}

public sealed record SupplierPaymentDetails(
    Guid ExpenseId,
    Guid SupplierPartyId,
    Guid FinancialAccountId,
    DateOnly PaymentDate,
    string? Description,
    decimal Amount,
    string? Currency = Currencies.Try);
