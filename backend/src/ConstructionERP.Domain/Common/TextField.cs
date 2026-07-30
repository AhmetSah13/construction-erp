namespace ConstructionERP.Domain.Common;

/// <summary>
/// Normalisation and length checks shared by the text properties of the business entities.
/// </summary>
/// <remarks>
/// Every stored text value is trimmed, and an optional value that is blank is stored as
/// <c>null</c> rather than as an empty string, so that "not provided" has exactly one
/// representation in the database.
/// </remarks>
internal static class TextField
{
    public static string Required(string? value, int maxLength, string fieldName)
    {
        var trimmed = value?.Trim();

        if (string.IsNullOrEmpty(trimmed))
        {
            throw new DomainRuleViolationException($"{fieldName} is required.");
        }

        if (trimmed.Length > maxLength)
        {
            throw new DomainRuleViolationException(
                $"{fieldName} must be at most {maxLength} characters.");
        }

        return trimmed;
    }

    public static string? Optional(string? value, int maxLength, string fieldName)
    {
        var trimmed = value?.Trim();

        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        if (trimmed.Length > maxLength)
        {
            throw new DomainRuleViolationException(
                $"{fieldName} must be at most {maxLength} characters.");
        }

        return trimmed;
    }
}
