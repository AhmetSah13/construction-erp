using ConstructionERP.Domain.Common;

namespace ConstructionERP.Domain.Finance;

/// <summary>
/// A monetary amount with an explicit currency. Never uses floating-point types.
/// </summary>
public sealed record Money
{
    public const int AmountPrecision = 18;
    public const int AmountScale = 2;

    public Money(decimal amount, string currency)
    {
        if (amount <= 0m)
        {
            throw new DomainRuleViolationException("Amount must be greater than zero.");
        }

        // Reject values that cannot be stored exactly in numeric(18,2).
        if (decimal.Round(amount, AmountScale) != amount)
        {
            throw new DomainRuleViolationException(
                $"Amount must have at most {AmountScale} decimal places.");
        }

        Amount = amount;
        Currency = Currencies.Normalize(currency);
    }

    public decimal Amount { get; }

    public string Currency { get; }
}
