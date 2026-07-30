using ConstructionERP.Domain.Common;

namespace ConstructionERP.Domain.Finance;

/// <summary>
/// Currencies the Finance module is willing to store. Only TRY is issued in this version;
/// the set exists so that the column and the model stay multi-currency-ready (assumption A-014).
/// </summary>
public static class Currencies
{
    public const string Try = "TRY";

    public const int CodeMaxLength = 3;

    public static bool IsSupported(string? currency) =>
        string.Equals(currency?.Trim(), Try, StringComparison.OrdinalIgnoreCase);

    public static string Normalize(string? currency)
    {
        var trimmed = currency?.Trim().ToUpperInvariant();

        if (string.IsNullOrEmpty(trimmed))
        {
            throw new DomainRuleViolationException("Currency is required.");
        }

        if (trimmed.Length > CodeMaxLength)
        {
            throw new DomainRuleViolationException(
                $"Currency must be at most {CodeMaxLength} characters.");
        }

        if (!IsSupported(trimmed))
        {
            throw new DomainRuleViolationException(
                $"Currency '{trimmed}' is not supported. Only {Try} is accepted in this version.");
        }

        return trimmed;
    }
}
