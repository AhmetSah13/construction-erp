using ConstructionERP.Domain.Common;

namespace ConstructionERP.Domain.Finance;

/// <summary>
/// An authoritative, append-only financial movement. Balances are derived by summing these
/// rows; there is no mutable balance column on Party, Project or FinancialAccount.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="SignedAmount"/> is positive when the company owes the party more (a posted
/// expense or a payment reversal) and negative when that liability falls (an expense
/// reversal or a supplier payment). Payments append settlement rows without rewriting
/// expense movements (ADR-007).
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
        Guid? financialAccountId,
        Guid? paymentId,
        Guid? customerReceivableId,
        Guid? customerCollectionId,
        FinancialPositionType positionType,
        FinancialMovementKind kind,
        decimal signedAmount,
        string currency,
        Guid? expenseId,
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
        FinancialAccountId = financialAccountId;
        PaymentId = paymentId;
        CustomerReceivableId = customerReceivableId;
        CustomerCollectionId = customerCollectionId;
        PositionType = positionType;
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

    /// <summary>Cash/bank account affected by payment (and later collection) movements.</summary>
    public Guid? FinancialAccountId { get; private set; }

    /// <summary>The payment document that caused this movement, when applicable.</summary>
    public Guid? PaymentId { get; private set; }

    /// <summary>The customer receivable document related to this movement.</summary>
    public Guid? CustomerReceivableId { get; private set; }

    /// <summary>The customer collection document that caused this movement.</summary>
    public Guid? CustomerCollectionId { get; private set; }

    public FinancialPositionType PositionType { get; private set; }

    public FinancialMovementKind Kind { get; private set; }

    /// <summary>
    /// Positive increases what the company owes the party; negative decreases it.
    /// </summary>
    public decimal SignedAmount { get; private set; }

    public string Currency { get; private set; }

    /// <summary>The expense document this movement relates to.</summary>
    public Guid? ExpenseId { get; private set; }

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
            financialAccountId: null,
            paymentId: null,
            customerReceivableId: null,
            customerCollectionId: null,
            FinancialPositionType.Payable,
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
            financialAccountId: null,
            paymentId: null,
            customerReceivableId: null,
            customerCollectionId: null,
            FinancialPositionType.Payable,
            FinancialMovementKind.SupplierExpenseLiabilityReversal,
            -original.Amount,
            original.Currency,
            reversal.Id,
            reversal.Description,
            reversal.ExpenseDate,
            recordedAtUtc);
    }

    public static FinancialMovement ForPostedPayment(
        SupplierPayment payment,
        Expense expense,
        DateTime recordedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(payment);
        ArgumentNullException.ThrowIfNull(expense);

        if (payment.Status != PaymentStatus.Posted)
        {
            throw new DomainRuleViolationException(
                "Only a posted payment can produce a settlement movement.");
        }

        if (payment.ExpenseId != expense.Id)
        {
            throw new DomainRuleViolationException(
                "The payment must reference the expense being settled.");
        }

        var description = payment.Description
                          ?? $"Payment {payment.PaymentNumber} for {expense.ExpenseNumber}";

        return new FinancialMovement(
            Guid.CreateVersion7(),
            payment.SupplierPartyId,
            expense.ProjectId,
            payment.FinancialAccountId,
            payment.Id,
            customerReceivableId: null,
            customerCollectionId: null,
            FinancialPositionType.Payable,
            FinancialMovementKind.SupplierPaymentSettlement,
            -payment.Amount,
            payment.Currency,
            payment.ExpenseId,
            description,
            payment.PaymentDate,
            recordedAtUtc);
    }

    public static FinancialMovement ForReversedPayment(
        SupplierPayment original,
        SupplierPayment reversal,
        Expense expense,
        DateTime recordedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(reversal);
        ArgumentNullException.ThrowIfNull(expense);

        if (original.Status != PaymentStatus.Reversed)
        {
            throw new DomainRuleViolationException(
                "Only a reversed payment can produce a settlement-reversal movement.");
        }

        if (reversal.ReversalOfPaymentId != original.Id)
        {
            throw new DomainRuleViolationException(
                "The reversal payment must reference the original payment.");
        }

        return new FinancialMovement(
            Guid.CreateVersion7(),
            original.SupplierPartyId,
            expense.ProjectId,
            original.FinancialAccountId,
            reversal.Id,
            customerReceivableId: null,
            customerCollectionId: null,
            FinancialPositionType.Payable,
            FinancialMovementKind.SupplierPaymentSettlementReversal,
            original.Amount,
            original.Currency,
            original.ExpenseId,
            reversal.Description ?? $"Reversal of {original.PaymentNumber}",
            reversal.PaymentDate,
            recordedAtUtc);
    }

    public static FinancialMovement ForPostedReceivable(
        CustomerReceivable receivable, DateTime recordedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(receivable);
        if (receivable.Status != ReceivableStatus.Posted)
            throw new DomainRuleViolationException("Only a posted receivable can produce a movement.");
        return new FinancialMovement(Guid.CreateVersion7(), receivable.CustomerPartyId,
            receivable.ProjectId, null, null, receivable.Id, null,
            FinancialPositionType.Receivable, FinancialMovementKind.CustomerReceivable,
            receivable.Amount, receivable.Currency, null, receivable.Description,
            receivable.ReceivableDate, recordedAtUtc);
    }

    public static FinancialMovement ForReversedReceivable(
        CustomerReceivable original, CustomerReceivable reversal, DateTime recordedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(original); ArgumentNullException.ThrowIfNull(reversal);
        if (original.Status != ReceivableStatus.Reversed || reversal.ReversalOfReceivableId != original.Id)
            throw new DomainRuleViolationException("The receivable reversal is not valid.");
        return new FinancialMovement(Guid.CreateVersion7(), original.CustomerPartyId,
            original.ProjectId, null, null, reversal.Id, null,
            FinancialPositionType.Receivable, FinancialMovementKind.CustomerReceivableReversal,
            -original.Amount, original.Currency, null, reversal.Description,
            reversal.ReceivableDate, recordedAtUtc);
    }

    public static FinancialMovement ForPostedCollection(
        CustomerCollection collection, CustomerReceivable receivable, DateTime recordedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(collection); ArgumentNullException.ThrowIfNull(receivable);
        if (collection.Status != CollectionStatus.Posted || collection.CustomerReceivableId != receivable.Id)
            throw new DomainRuleViolationException("Only a posted collection for the receivable can produce a movement.");
        return new FinancialMovement(Guid.CreateVersion7(), collection.CustomerPartyId,
            receivable.ProjectId, collection.FinancialAccountId, null, receivable.Id, collection.Id,
            FinancialPositionType.Receivable, FinancialMovementKind.CustomerCollectionSettlement,
            -collection.Amount, collection.Currency, null,
            collection.Description ?? $"Collection {collection.CollectionNumber} for {receivable.ReceivableNumber}",
            collection.CollectionDate, recordedAtUtc);
    }

    public static FinancialMovement ForReversedCollection(
        CustomerCollection original, CustomerCollection reversal, CustomerReceivable receivable,
        DateTime recordedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(original); ArgumentNullException.ThrowIfNull(reversal);
        ArgumentNullException.ThrowIfNull(receivable);
        if (original.Status != CollectionStatus.Reversed || reversal.ReversalOfCollectionId != original.Id)
            throw new DomainRuleViolationException("The collection reversal is not valid.");
        return new FinancialMovement(Guid.CreateVersion7(), original.CustomerPartyId,
            receivable.ProjectId, original.FinancialAccountId, null, receivable.Id, reversal.Id,
            FinancialPositionType.Receivable, FinancialMovementKind.CustomerCollectionSettlementReversal,
            original.Amount, original.Currency, null,
            reversal.Description ?? $"Reversal of {original.CollectionNumber}",
            reversal.CollectionDate, recordedAtUtc);
    }
}
