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
/// <para>
/// Account-position movements (opening balances and their reversals) have no party at all;
/// their <see cref="SignedAmount"/> is the signed effect on the cash or bank account, so an
/// account that begins overdrawn is representable (ADR-010).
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
        Guid? partyId,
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
        DateTime recordedAtUtc,
        Guid? financialOpeningEntryId = null,
        Guid? supplierReturnId = null,
        Guid? projectMaterialIssueId = null,
        Guid? projectMaterialReturnId = null,
        Guid? customerReturnId = null)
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

        // Every position names exactly the identities ADR-007's table requires, and no others.
        switch (positionType)
        {
            case FinancialPositionType.Account:
                if (partyId is not null)
                {
                    throw new DomainRuleViolationException(
                        "An account-position movement cannot name a party.");
                }

                if (financialAccountId is null)
                {
                    throw new DomainRuleViolationException(
                        "An account-position movement must name a financial account.");
                }

                break;

            case FinancialPositionType.ProjectCost:
                if (partyId is not null)
                {
                    throw new DomainRuleViolationException(
                        "A project-cost movement cannot name a party.");
                }

                if (financialAccountId is not null)
                {
                    throw new DomainRuleViolationException(
                        "A project-cost movement cannot name a financial account.");
                }

                if (expenseId is not null)
                {
                    throw new DomainRuleViolationException(
                        "A project-cost movement cannot name an expense.");
                }

                if (projectId is null || projectId == Guid.Empty)
                {
                    throw new DomainRuleViolationException(
                        "A project-cost movement must name a project.");
                }

                break;

            default:
                if (partyId is null || partyId == Guid.Empty)
                {
                    throw new DomainRuleViolationException(
                        "A payable or receivable movement must name a party.");
                }

                break;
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
        FinancialOpeningEntryId = financialOpeningEntryId;
        SupplierReturnId = supplierReturnId;
        ProjectMaterialIssueId = projectMaterialIssueId;
        ProjectMaterialReturnId = projectMaterialReturnId;
        CustomerReturnId = customerReturnId;
    }

    public Guid Id { get; private set; }

    /// <summary>
    /// The party whose current account this movement affects. Null only for account-position
    /// movements, which have no party (ADR-010).
    /// </summary>
    public Guid? PartyId { get; private set; }

    public Guid? ProjectId { get; private set; }

    /// <summary>Cash/bank account affected by payment (and later collection) movements.</summary>
    public Guid? FinancialAccountId { get; private set; }

    /// <summary>The payment document that caused this movement, when applicable.</summary>
    public Guid? PaymentId { get; private set; }

    /// <summary>The customer receivable document related to this movement.</summary>
    public Guid? CustomerReceivableId { get; private set; }

    /// <summary>The customer collection document that caused this movement.</summary>
    public Guid? CustomerCollectionId { get; private set; }

    /// <summary>
    /// The opening entry that caused this movement — the posted entry for an opening movement,
    /// the counter-record for a reversal movement. This is the authoritative link; nothing may
    /// be inferred from the opening number's prefix.
    /// </summary>
    public Guid? FinancialOpeningEntryId { get; private set; }

    /// <summary>
    /// The supplier return that caused this movement. It is the authoritative, typed source
    /// identity of a return credit and its reversal; nothing is inferred from the return number.
    /// </summary>
    public Guid? SupplierReturnId { get; private set; }

    /// <summary>
    /// The project material issue that caused this movement — the authoritative, typed source
    /// identity of its cost charge and reversal (ADR-007 INV-06 amendment).
    /// </summary>
    public Guid? ProjectMaterialIssueId { get; private set; }

    /// <summary>
    /// The project material return that caused this movement — the authoritative, typed source
    /// identity of its cost credit and reversal.
    /// </summary>
    public Guid? ProjectMaterialReturnId { get; private set; }

    /// <summary>
    /// The customer return that caused this movement — the authoritative, typed source identity
    /// of its receivable credit and reversal (ADR-011 INV-07).
    /// </summary>
    public Guid? CustomerReturnId { get; private set; }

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

    /// <summary>
    /// The single credit a posted supplier return appends against the payable its goods receipt
    /// raised. The company owes the supplier less, but no money moves: a refund would be a
    /// separate cash event and is out of scope.
    /// </summary>
    public static FinancialMovement ForSupplierReturnCredit(
        Guid supplierReturnId,
        string returnNumber,
        Expense expense,
        decimal amount,
        DateOnly valueDate,
        DateTime recordedAtUtc) =>
        ForSupplierReturn(
            supplierReturnId,
            $"Tedarikçi iadesi {returnNumber}",
            expense,
            FinancialMovementKind.SupplierReturnCredit,
            -EnsurePositive(amount),
            valueDate,
            recordedAtUtc);

    /// <summary>
    /// The equal and opposite movement a supplier-return reversal appends, restoring the
    /// receipt liability the credit reduced.
    /// </summary>
    public static FinancialMovement ForReversedSupplierReturnCredit(
        Guid supplierReturnId,
        string returnNumber,
        Expense expense,
        decimal amount,
        DateOnly valueDate,
        DateTime recordedAtUtc) =>
        ForSupplierReturn(
            supplierReturnId,
            $"Tedarikçi iade iptali {returnNumber}",
            expense,
            FinancialMovementKind.SupplierReturnCreditReversal,
            EnsurePositive(amount),
            valueDate,
            recordedAtUtc);

    private static FinancialMovement ForSupplierReturn(
        Guid supplierReturnId,
        string description,
        Expense expense,
        FinancialMovementKind kind,
        decimal signedAmount,
        DateOnly valueDate,
        DateTime recordedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(expense);

        if (supplierReturnId == Guid.Empty)
        {
            throw new DomainRuleViolationException("Supplier return identifier is required.");
        }

        if (expense.Status != ExpenseStatus.Posted
            || expense.SourceType != ExpenseSourceType.PurchaseReceipt)
        {
            throw new DomainRuleViolationException(
                "Only a posted goods-receipt expense can carry a supplier return credit.");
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
            kind,
            signedAmount,
            expense.Currency,
            expense.Id,
            description,
            valueDate,
            recordedAtUtc,
            financialOpeningEntryId: null,
            supplierReturnId);
    }

    private static decimal EnsurePositive(decimal amount) => amount > 0m
        ? amount
        : throw new DomainRuleViolationException(
            "A supplier return credit amount must be greater than zero.");

    /// <summary>
    /// The single charge a posted project material issue appends: the frozen cost of the
    /// material it consumed, with no party, account or expense (ADR-007 INV-06 amendment).
    /// </summary>
    public static FinancialMovement ForProjectMaterialIssueCost(
        Guid projectMaterialIssueId,
        Guid projectId,
        string issueNumber,
        decimal amount,
        DateOnly valueDate,
        DateTime recordedAtUtc) =>
        new(
            Guid.CreateVersion7(),
            partyId: null,
            projectId,
            financialAccountId: null,
            paymentId: null,
            customerReceivableId: null,
            customerCollectionId: null,
            FinancialPositionType.ProjectCost,
            FinancialMovementKind.ProjectMaterialIssueCost,
            EnsurePositive(amount),
            Currencies.Try,
            expenseId: null,
            $"Proje malzeme çıkışı {issueNumber}",
            valueDate,
            recordedAtUtc,
            financialOpeningEntryId: null,
            supplierReturnId: null,
            projectMaterialIssueId);

    /// <summary>The equal and opposite movement a project material issue reversal appends.</summary>
    public static FinancialMovement ForReversedProjectMaterialIssueCost(
        Guid projectMaterialIssueId,
        Guid projectId,
        string issueNumber,
        decimal amount,
        DateOnly valueDate,
        DateTime recordedAtUtc) =>
        new(
            Guid.CreateVersion7(),
            partyId: null,
            projectId,
            financialAccountId: null,
            paymentId: null,
            customerReceivableId: null,
            customerCollectionId: null,
            FinancialPositionType.ProjectCost,
            FinancialMovementKind.ProjectMaterialIssueCostReversal,
            -EnsurePositive(amount),
            Currencies.Try,
            expenseId: null,
            $"Proje malzeme çıkışı iptali {issueNumber}",
            valueDate,
            recordedAtUtc,
            financialOpeningEntryId: null,
            supplierReturnId: null,
            projectMaterialIssueId);

    /// <summary>
    /// The single credit a posted project material return appends: the project's cost falls by
    /// the amount the return recovered from the frozen issue line.
    /// </summary>
    public static FinancialMovement ForProjectMaterialReturnCredit(
        Guid projectMaterialReturnId,
        Guid projectId,
        string returnNumber,
        decimal amount,
        DateOnly valueDate,
        DateTime recordedAtUtc) =>
        new(
            Guid.CreateVersion7(),
            partyId: null,
            projectId,
            financialAccountId: null,
            paymentId: null,
            customerReceivableId: null,
            customerCollectionId: null,
            FinancialPositionType.ProjectCost,
            FinancialMovementKind.ProjectMaterialReturnCredit,
            -EnsurePositive(amount),
            Currencies.Try,
            expenseId: null,
            $"Proje malzeme iadesi {returnNumber}",
            valueDate,
            recordedAtUtc,
            financialOpeningEntryId: null,
            supplierReturnId: null,
            projectMaterialIssueId: null,
            projectMaterialReturnId);

    /// <summary>The equal and opposite movement a project material return reversal appends.</summary>
    public static FinancialMovement ForReversedProjectMaterialReturnCredit(
        Guid projectMaterialReturnId,
        Guid projectId,
        string returnNumber,
        decimal amount,
        DateOnly valueDate,
        DateTime recordedAtUtc) =>
        new(
            Guid.CreateVersion7(),
            partyId: null,
            projectId,
            financialAccountId: null,
            paymentId: null,
            customerReceivableId: null,
            customerCollectionId: null,
            FinancialPositionType.ProjectCost,
            FinancialMovementKind.ProjectMaterialReturnCreditReversal,
            EnsurePositive(amount),
            Currencies.Try,
            expenseId: null,
            $"Proje malzeme iadesi iptali {returnNumber}",
            valueDate,
            recordedAtUtc,
            financialOpeningEntryId: null,
            supplierReturnId: null,
            projectMaterialIssueId: null,
            projectMaterialReturnId);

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

        if (payment.TargetsOpeningEntry)
        {
            throw new DomainRuleViolationException(
                "A payment targeting an opening entry cannot settle an expense.");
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

        if (original.TargetsOpeningEntry || original.ExpenseId != expense.Id)
        {
            throw new DomainRuleViolationException(
                "The reversal must reference the expense the original payment settled.");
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
        if (collection.Status != CollectionStatus.Posted || collection.CustomerReceivableId != receivable.Id
            || collection.TargetsOpeningEntry)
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
        if (original.Status != CollectionStatus.Reversed || reversal.ReversalOfCollectionId != original.Id
            || original.TargetsOpeningEntry || original.CustomerReceivableId != receivable.Id)
            throw new DomainRuleViolationException("The collection reversal is not valid.");
        return new FinancialMovement(Guid.CreateVersion7(), original.CustomerPartyId,
            receivable.ProjectId, original.FinancialAccountId, null, receivable.Id, reversal.Id,
            FinancialPositionType.Receivable, FinancialMovementKind.CustomerCollectionSettlementReversal,
            original.Amount, original.Currency, null,
            reversal.Description ?? $"Reversal of {original.CollectionNumber}",
            reversal.CollectionDate, recordedAtUtc);
    }

    /// <summary>
    /// The single credit a posted customer return appends against the receivable its material
    /// sale raised. The customer is owed less, but no cash moves: a refund would be a separate
    /// cash event and is out of scope (ADR-011 INV-07 return-refund decision gate).
    /// </summary>
    public static FinancialMovement ForCustomerReturnCredit(
        Guid customerReturnId,
        string returnNumber,
        CustomerReceivable receivable,
        decimal amount,
        DateOnly valueDate,
        DateTime recordedAtUtc) =>
        ForCustomerReturn(
            customerReturnId,
            $"Müşteri iadesi {returnNumber}",
            receivable,
            FinancialMovementKind.CustomerReturnCredit,
            -EnsurePositive(amount),
            valueDate,
            recordedAtUtc);

    /// <summary>
    /// The equal and opposite movement a customer-return reversal appends, restoring the
    /// receivable the credit reduced.
    /// </summary>
    public static FinancialMovement ForReversedCustomerReturnCredit(
        Guid customerReturnId,
        string returnNumber,
        CustomerReceivable receivable,
        decimal amount,
        DateOnly valueDate,
        DateTime recordedAtUtc) =>
        ForCustomerReturn(
            customerReturnId,
            $"Müşteri iade iptali {returnNumber}",
            receivable,
            FinancialMovementKind.CustomerReturnCreditReversal,
            EnsurePositive(amount),
            valueDate,
            recordedAtUtc);

    private static FinancialMovement ForCustomerReturn(
        Guid customerReturnId,
        string description,
        CustomerReceivable receivable,
        FinancialMovementKind kind,
        decimal signedAmount,
        DateOnly valueDate,
        DateTime recordedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(receivable);

        if (customerReturnId == Guid.Empty)
        {
            throw new DomainRuleViolationException("Customer return identifier is required.");
        }

        if (receivable.Status != ReceivableStatus.Posted
            || receivable.SourceType != CustomerReceivableSourceType.MaterialSale)
        {
            throw new DomainRuleViolationException(
                "Only a posted material-sale receivable can carry a customer return credit.");
        }

        return new FinancialMovement(
            Guid.CreateVersion7(),
            receivable.CustomerPartyId,
            receivable.ProjectId,
            financialAccountId: null,
            paymentId: null,
            receivable.Id,
            customerCollectionId: null,
            FinancialPositionType.Receivable,
            kind,
            signedAmount,
            receivable.Currency,
            expenseId: null,
            description,
            valueDate,
            recordedAtUtc,
            financialOpeningEntryId: null,
            supplierReturnId: null,
            projectMaterialIssueId: null,
            projectMaterialReturnId: null,
            customerReturnId);
    }

    /// <summary>
    /// The single authoritative movement a posted opening entry appends. Supplier and customer
    /// openings increase the party position; an account opening carries the signed amount.
    /// </summary>
    public static FinancialMovement ForPostedOpeningEntry(
        FinancialOpeningEntry entry,
        DateTime recordedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (entry.Status != FinancialOpeningEntryStatus.Posted)
        {
            throw new DomainRuleViolationException(
                "Only a posted opening entry can produce an opening movement.");
        }

        if (entry.ReversalOfOpeningEntryId is not null)
        {
            throw new DomainRuleViolationException(
                "A reversal counter-record produces a reversal movement, not an opening movement.");
        }

        var (positionType, kind) = OpeningClassification(entry.Type, reversal: false);

        return new FinancialMovement(
            Guid.CreateVersion7(),
            entry.PartyId,
            entry.ProjectId,
            entry.FinancialAccountId,
            paymentId: null,
            customerReceivableId: null,
            customerCollectionId: null,
            positionType,
            kind,
            entry.Amount,
            entry.Currency,
            expenseId: null,
            entry.Description,
            entry.OpeningDate,
            recordedAtUtc,
            entry.Id);
    }

    /// <summary>
    /// The single equal and opposite movement an opening reversal appends. It references the
    /// counter-record, so each opening-entry row carries exactly one movement.
    /// </summary>
    public static FinancialMovement ForReversedOpeningEntry(
        FinancialOpeningEntry original,
        FinancialOpeningEntry reversal,
        DateTime recordedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(reversal);

        if (original.Status != FinancialOpeningEntryStatus.Reversed)
        {
            throw new DomainRuleViolationException(
                "Only a reversed opening entry can produce an opening-reversal movement.");
        }

        if (reversal.ReversalOfOpeningEntryId != original.Id)
        {
            throw new DomainRuleViolationException(
                "The reversal entry must reference the original opening entry.");
        }

        var (positionType, kind) = OpeningClassification(original.Type, reversal: true);

        return new FinancialMovement(
            Guid.CreateVersion7(),
            original.PartyId,
            original.ProjectId,
            original.FinancialAccountId,
            paymentId: null,
            customerReceivableId: null,
            customerCollectionId: null,
            positionType,
            kind,
            -original.Amount,
            original.Currency,
            expenseId: null,
            reversal.Description,
            reversal.OpeningDate,
            recordedAtUtc,
            reversal.Id);
    }

    /// <summary>
    /// The settlement movement a posted supplier payment appends when it targets an opening
    /// payable. It re-uses the ordinary settlement kind — the money leaving the account is the
    /// same event — and carries the opening entry as its authoritative target.
    /// </summary>
    public static FinancialMovement ForPostedPaymentAgainstOpening(
        SupplierPayment payment,
        FinancialOpeningEntry openingEntry,
        DateTime recordedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(payment);
        ArgumentNullException.ThrowIfNull(openingEntry);

        if (payment.Status != PaymentStatus.Posted)
        {
            throw new DomainRuleViolationException(
                "Only a posted payment can produce a settlement movement.");
        }

        EnsureSettleableSupplierOpening(payment.SupplierOpeningEntryId, openingEntry);

        return new FinancialMovement(
            Guid.CreateVersion7(),
            payment.SupplierPartyId,
            openingEntry.ProjectId,
            payment.FinancialAccountId,
            payment.Id,
            customerReceivableId: null,
            customerCollectionId: null,
            FinancialPositionType.Payable,
            FinancialMovementKind.SupplierPaymentSettlement,
            -payment.Amount,
            payment.Currency,
            expenseId: null,
            payment.Description
                ?? $"Payment {payment.PaymentNumber} for {openingEntry.OpeningNumber}",
            payment.PaymentDate,
            recordedAtUtc,
            openingEntry.Id);
    }

    public static FinancialMovement ForReversedPaymentAgainstOpening(
        SupplierPayment original,
        SupplierPayment reversal,
        FinancialOpeningEntry openingEntry,
        DateTime recordedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(reversal);
        ArgumentNullException.ThrowIfNull(openingEntry);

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

        EnsureSettleableSupplierOpening(original.SupplierOpeningEntryId, openingEntry);

        return new FinancialMovement(
            Guid.CreateVersion7(),
            original.SupplierPartyId,
            openingEntry.ProjectId,
            original.FinancialAccountId,
            reversal.Id,
            customerReceivableId: null,
            customerCollectionId: null,
            FinancialPositionType.Payable,
            FinancialMovementKind.SupplierPaymentSettlementReversal,
            original.Amount,
            original.Currency,
            expenseId: null,
            reversal.Description ?? $"Reversal of {original.PaymentNumber}",
            reversal.PaymentDate,
            recordedAtUtc,
            openingEntry.Id);
    }

    /// <summary>
    /// The settlement movement a posted customer collection appends when it targets an opening
    /// receivable.
    /// </summary>
    public static FinancialMovement ForPostedCollectionAgainstOpening(
        CustomerCollection collection,
        FinancialOpeningEntry openingEntry,
        DateTime recordedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(collection);
        ArgumentNullException.ThrowIfNull(openingEntry);

        if (collection.Status != CollectionStatus.Posted)
        {
            throw new DomainRuleViolationException(
                "Only a posted collection can produce a settlement movement.");
        }

        EnsureSettleableCustomerOpening(collection.CustomerOpeningEntryId, openingEntry);

        return new FinancialMovement(
            Guid.CreateVersion7(),
            collection.CustomerPartyId,
            openingEntry.ProjectId,
            collection.FinancialAccountId,
            paymentId: null,
            customerReceivableId: null,
            collection.Id,
            FinancialPositionType.Receivable,
            FinancialMovementKind.CustomerCollectionSettlement,
            -collection.Amount,
            collection.Currency,
            expenseId: null,
            collection.Description
                ?? $"Collection {collection.CollectionNumber} for {openingEntry.OpeningNumber}",
            collection.CollectionDate,
            recordedAtUtc,
            openingEntry.Id);
    }

    public static FinancialMovement ForReversedCollectionAgainstOpening(
        CustomerCollection original,
        CustomerCollection reversal,
        FinancialOpeningEntry openingEntry,
        DateTime recordedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(reversal);
        ArgumentNullException.ThrowIfNull(openingEntry);

        if (original.Status != CollectionStatus.Reversed)
        {
            throw new DomainRuleViolationException(
                "Only a reversed collection can produce a settlement-reversal movement.");
        }

        if (reversal.ReversalOfCollectionId != original.Id)
        {
            throw new DomainRuleViolationException(
                "The reversal collection must reference the original collection.");
        }

        EnsureSettleableCustomerOpening(original.CustomerOpeningEntryId, openingEntry);

        return new FinancialMovement(
            Guid.CreateVersion7(),
            original.CustomerPartyId,
            openingEntry.ProjectId,
            original.FinancialAccountId,
            paymentId: null,
            customerReceivableId: null,
            reversal.Id,
            FinancialPositionType.Receivable,
            FinancialMovementKind.CustomerCollectionSettlementReversal,
            original.Amount,
            original.Currency,
            expenseId: null,
            reversal.Description ?? $"Reversal of {original.CollectionNumber}",
            reversal.CollectionDate,
            recordedAtUtc,
            openingEntry.Id);
    }

    private static void EnsureSettleableSupplierOpening(
        Guid? targetId,
        FinancialOpeningEntry openingEntry)
    {
        if (targetId != openingEntry.Id)
        {
            throw new DomainRuleViolationException(
                "The payment must reference the opening entry being settled.");
        }

        if (openingEntry.Type != FinancialOpeningEntryType.SupplierPayable)
        {
            throw new DomainRuleViolationException(
                "Only a supplier payable opening entry can be settled by a payment.");
        }

        EnsureActivePostedOpening(openingEntry);
    }

    private static void EnsureSettleableCustomerOpening(
        Guid? targetId,
        FinancialOpeningEntry openingEntry)
    {
        if (targetId != openingEntry.Id)
        {
            throw new DomainRuleViolationException(
                "The collection must reference the opening entry being settled.");
        }

        if (openingEntry.Type != FinancialOpeningEntryType.CustomerReceivable)
        {
            throw new DomainRuleViolationException(
                "Only a customer receivable opening entry can be settled by a collection.");
        }

        EnsureActivePostedOpening(openingEntry);
    }

    private static void EnsureActivePostedOpening(FinancialOpeningEntry openingEntry)
    {
        if (!openingEntry.IsActivePostedOpening)
        {
            throw new DomainRuleViolationException(
                "Only an active posted opening entry can be settled.");
        }
    }

    private static (FinancialPositionType PositionType, FinancialMovementKind Kind)
        OpeningClassification(FinancialOpeningEntryType type, bool reversal) =>
        type switch
        {
            FinancialOpeningEntryType.SupplierPayable => (
                FinancialPositionType.Payable,
                reversal
                    ? FinancialMovementKind.SupplierOpeningPayableReversal
                    : FinancialMovementKind.SupplierOpeningPayable),

            FinancialOpeningEntryType.CustomerReceivable => (
                FinancialPositionType.Receivable,
                reversal
                    ? FinancialMovementKind.CustomerOpeningReceivableReversal
                    : FinancialMovementKind.CustomerOpeningReceivable),

            FinancialOpeningEntryType.FinancialAccountBalance => (
                FinancialPositionType.Account,
                reversal
                    ? FinancialMovementKind.FinancialAccountOpeningBalanceReversal
                    : FinancialMovementKind.FinancialAccountOpeningBalance),

            _ => throw new DomainRuleViolationException(
                "An unknown opening entry type was supplied."),
        };
}
