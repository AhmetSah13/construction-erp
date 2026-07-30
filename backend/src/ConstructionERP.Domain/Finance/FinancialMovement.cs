using ConstructionERP.Domain.Common;

namespace ConstructionERP.Domain.Finance;

/// <summary>
/// An authoritative, append-only financial movement. Balances are derived by summing these
/// rows; there is no mutable balance column on Party or Project.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="SignedAmount"/> is positive when the company owes the party more (a posted
/// expense) and negative when that liability is cancelled (a reversal). Future payment
/// movements will use the same table without rewriting posted expense rows.
/// </para>
/// </remarks>
public sealed class FinancialMovement
{
    public const int DescriptionMaxLength = 500;
    public const int CurrencyMaxLength = Currencies.CodeMaxLength;

    private FinancialMovement()
    {
        Currency = string.Empty;
        Description = string.Empty;
    }

    private FinancialMovement(
        Guid id,
        Guid partyId,
        Guid? projectId,
        FinancialMovementKind kind,
        decimal signedAmount,
        string currency,
        Guid expenseId,
        string description,
        DateOnly valueDate,
        DateTime recordedAtUtc)
    {
        if (signedAmount == 0m)
        {
            throw new DomainRuleViolationException("A financial movement amount cannot be zero.");
        }

        if (decimal.Round(signedAmount, Money.AmountScale) != signedAmount)
        {
            throw new DomainRuleViolationException(
                $"Movement amount must have at most {Money.AmountScale} decimal places.");
        }

        if (!Enum.IsDefined(kind))
        {
            throw new DomainRuleViolationException("An unknown financial movement kind was supplied.");
        }

        Id = id;
        PartyId = partyId;
        ProjectId = projectId;
        Kind = kind;
        SignedAmount = signedAmount;
        Currency = Currencies.Normalize(currency);
        ExpenseId = expenseId;
        Description = TextField.Required(description, DescriptionMaxLength, "Description");
        ValueDate = valueDate;
        RecordedAtUtc = recordedAtUtc;
    }

    public Guid Id { get; private set; }

    public Guid PartyId { get; private set; }

    public Guid? ProjectId { get; private set; }

    public FinancialMovementKind Kind { get; private set; }

    /// <summary>
    /// Positive increases what the company owes the party; negative decreases it.
    /// </summary>
    public decimal SignedAmount { get; private set; }

    public string Currency { get; private set; }

    /// <summary>The expense document that caused this movement.</summary>
    public Guid ExpenseId { get; private set; }

    public string Description { get; private set; }

    public DateOnly ValueDate { get; private set; }

    public DateTime RecordedAtUtc { get; private set; }

    public static FinancialMovement ForPostedExpense(Expense expense, DateTime recordedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(expense);

        if (expense.Status != ExpenseStatus.Posted)
        {
            throw new DomainRuleViolationException(
                "Only a posted expense can produce a liability movement.");
        }

        return new FinancialMovement(
            Guid.CreateVersion7(),
            expense.SupplierPartyId,
            expense.ProjectId,
            FinancialMovementKind.SupplierExpenseLiability,
            expense.Amount,
            expense.Currency,
            expense.Id,
            expense.Description,
            expense.ExpenseDate,
            recordedAtUtc);
    }

    public static FinancialMovement ForReversedExpense(
        Expense original,
        Expense reversal,
        DateTime recordedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(reversal);

        if (original.Status != ExpenseStatus.Reversed)
        {
            throw new DomainRuleViolationException(
                "Only a reversed expense can produce a liability-reversal movement.");
        }

        if (reversal.ReversalOfExpenseId != original.Id)
        {
            throw new DomainRuleViolationException(
                "The reversal expense must reference the original expense.");
        }

        return new FinancialMovement(
            Guid.CreateVersion7(),
            original.SupplierPartyId,
            original.ProjectId,
            FinancialMovementKind.SupplierExpenseLiabilityReversal,
            -original.Amount,
            original.Currency,
            reversal.Id,
            reversal.Description,
            reversal.ExpenseDate,
            recordedAtUtc);
    }
}
