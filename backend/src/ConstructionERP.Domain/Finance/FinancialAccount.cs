using ConstructionERP.Domain.Common;

namespace ConstructionERP.Domain.Finance;

/// <summary>
/// A cash or bank account that payment outflows (and later collections) are attributed to.
/// </summary>
/// <remarks>
/// There is deliberately no mutable balance column: the balance is the sum of movements that
/// reference this account (ADR-007). Opening balances are out of scope for this version.
/// </remarks>
public sealed class FinancialAccount
{
    public const int CodeMaxLength = 50;
    public const int NameMaxLength = 200;
    public const int CurrencyMaxLength = Currencies.CodeMaxLength;

    private FinancialAccount()
    {
        Code = string.Empty;
        NormalizedCode = string.Empty;
        Name = string.Empty;
        Currency = string.Empty;
    }

    private FinancialAccount(Guid id, FinancialAccountDetails details, DateTime utcNow)
    {
        Id = id;
        CreatedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
        Code = string.Empty;
        NormalizedCode = string.Empty;
        Name = string.Empty;
        Currency = string.Empty;

        Apply(details);
    }

    public Guid Id { get; private set; }

    public string Code { get; private set; }

    public string NormalizedCode { get; private set; }

    public string Name { get; private set; }

    public FinancialAccountType Type { get; private set; }

    public string Currency { get; private set; }

    public bool IsArchived { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public bool IsAssignable => !IsArchived;

    public static FinancialAccount Create(FinancialAccountDetails details, DateTime utcNow) =>
        new(Guid.CreateVersion7(), details, utcNow);

    public void Update(FinancialAccountDetails details, DateTime utcNow)
    {
        EnsureNotArchived();
        Apply(details);
        UpdatedAtUtc = utcNow;
    }

    public void Archive(DateTime utcNow)
    {
        EnsureNotArchived();
        IsArchived = true;
        UpdatedAtUtc = utcNow;
    }

    public static string NormalizeCode(string? code) =>
        (code ?? string.Empty).Trim().ToUpperInvariant();

    private void Apply(FinancialAccountDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);

        if (!Enum.IsDefined(details.Type))
        {
            throw new DomainRuleViolationException("An unknown financial account type was supplied.");
        }

        Code = TextField.Required(details.Code, CodeMaxLength, "Code");
        NormalizedCode = NormalizeCode(Code);
        Name = TextField.Required(details.Name, NameMaxLength, "Name");
        Type = details.Type;
        Currency = Currencies.Normalize(details.Currency ?? Currencies.Try);
    }

    private void EnsureNotArchived()
    {
        if (IsArchived)
        {
            throw new ArchivedRecordModificationException(
                "An archived financial account cannot be modified.");
        }
    }
}

public sealed record FinancialAccountDetails(
    string? Code,
    string? Name,
    FinancialAccountType Type,
    string? Currency = Currencies.Try);
