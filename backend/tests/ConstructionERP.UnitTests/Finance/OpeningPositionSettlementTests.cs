using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Finance;

namespace ConstructionERP.UnitTests.Finance;

/// <summary>
/// The exactly-one-target rule on payments and collections, and the settlement movements an
/// opening payable or opening receivable produces (ADR-010).
/// </summary>
public sealed class OpeningPositionSettlementTests
{
    private static readonly DateTime Now = new(2026, 7, 31, 9, 0, 0, DateTimeKind.Utc);
    private static readonly Guid PartyId = Guid.Parse("0198f2d0-0000-7000-8000-000000000601");
    private static readonly Guid AccountId = Guid.Parse("0198f2d0-0000-7000-8000-000000000602");
    private static readonly Guid ProjectId = Guid.Parse("0198f2d0-0000-7000-8000-000000000603");
    private static readonly Guid ExpenseId = Guid.Parse("0198f2d0-0000-7000-8000-000000000604");
    private static readonly Guid ReceivableId = Guid.Parse("0198f2d0-0000-7000-8000-000000000605");

    [Fact]
    public void Payment_RequiresExactlyOneTarget()
    {
        Assert.Throws<DomainRuleViolationException>(() =>
            CreatePayment(PaymentDetails(40_000m) with { ExpenseId = null }));

        Assert.Throws<DomainRuleViolationException>(() =>
            CreatePayment(PaymentDetails(40_000m) with
            {
                SupplierOpeningEntryId = Guid.CreateVersion7(),
            }));
    }

    [Fact]
    public void Collection_RequiresExactlyOneTarget()
    {
        Assert.Throws<DomainRuleViolationException>(() =>
            CreateCollection(CollectionDetails(40_000m) with { CustomerReceivableId = null }));

        Assert.Throws<DomainRuleViolationException>(() =>
            CreateCollection(CollectionDetails(40_000m) with
            {
                CustomerOpeningEntryId = Guid.CreateVersion7(),
            }));
    }

    [Fact]
    public void PaymentAgainstOpening_KnowsItsTargetWithoutReadingTheReferenceNumber()
    {
        var entry = PostedOpening(FinancialOpeningEntryType.SupplierPayable, 100_000m);

        var payment = CreatePayment(OpeningPaymentDetails(entry.Id, 40_000m));

        Assert.True(payment.TargetsOpeningEntry);
        Assert.Equal(entry.Id, payment.SupplierOpeningEntryId);
        Assert.Null(payment.ExpenseId);
    }

    [Fact]
    public void PostedPaymentAgainstOpening_AppendsOneNegativePayableSettlementMovement()
    {
        var entry = PostedOpening(FinancialOpeningEntryType.SupplierPayable, 100_000m, ProjectId);
        var payment = CreatePayment(OpeningPaymentDetails(entry.Id, 40_000m));
        payment.Post(Now.AddMinutes(1));

        var movement = FinancialMovement.ForPostedPaymentAgainstOpening(payment, entry, Now);

        Assert.Equal(FinancialPositionType.Payable, movement.PositionType);
        Assert.Equal(FinancialMovementKind.SupplierPaymentSettlement, movement.Kind);
        Assert.Equal(-40_000m, movement.SignedAmount);
        Assert.Equal(payment.Id, movement.PaymentId);
        Assert.Equal(entry.Id, movement.FinancialOpeningEntryId);
        Assert.Equal(AccountId, movement.FinancialAccountId);
        Assert.Equal(PartyId, movement.PartyId);
        Assert.Equal(ProjectId, movement.ProjectId);
        Assert.Null(movement.ExpenseId);
    }

    [Fact]
    public void ReversedPaymentAgainstOpening_AppendsTheEqualOppositeMovement()
    {
        var entry = PostedOpening(FinancialOpeningEntryType.SupplierPayable, 100_000m);
        var payment = CreatePayment(OpeningPaymentDetails(entry.Id, 40_000m));
        payment.Post(Now.AddMinutes(1));
        payment.MarkReversed(Now.AddMinutes(2));
        var reversalId = Guid.CreateVersion7();
        var reversal = SupplierPayment.CreateReversal(
            reversalId, payment, SupplierPayment.GeneratePaymentNumber(Now, reversalId), Now);

        var movement = FinancialMovement.ForReversedPaymentAgainstOpening(
            payment, reversal, entry, Now);

        Assert.Equal(FinancialMovementKind.SupplierPaymentSettlementReversal, movement.Kind);
        Assert.Equal(40_000m, movement.SignedAmount);
        Assert.Equal(reversal.Id, movement.PaymentId);
        Assert.Equal(entry.Id, movement.FinancialOpeningEntryId);

        // The counter-record inherits the target, so it settles the same opening entry.
        Assert.Equal(entry.Id, reversal.SupplierOpeningEntryId);
    }

    [Fact]
    public void PostedCollectionAgainstOpening_AppendsOneNegativeReceivableSettlementMovement()
    {
        var entry = PostedOpening(FinancialOpeningEntryType.CustomerReceivable, 100_000m, ProjectId);
        var collection = CreateCollection(OpeningCollectionDetails(entry.Id, 40_000m));
        collection.Post(Now.AddMinutes(1));

        var movement = FinancialMovement.ForPostedCollectionAgainstOpening(collection, entry, Now);

        Assert.Equal(FinancialPositionType.Receivable, movement.PositionType);
        Assert.Equal(FinancialMovementKind.CustomerCollectionSettlement, movement.Kind);
        Assert.Equal(-40_000m, movement.SignedAmount);
        Assert.Equal(collection.Id, movement.CustomerCollectionId);
        Assert.Equal(entry.Id, movement.FinancialOpeningEntryId);
        Assert.Equal(ProjectId, movement.ProjectId);
        Assert.Null(movement.CustomerReceivableId);
    }

    [Fact]
    public void ReversedCollectionAgainstOpening_AppendsTheEqualOppositeMovement()
    {
        var entry = PostedOpening(FinancialOpeningEntryType.CustomerReceivable, 100_000m);
        var collection = CreateCollection(OpeningCollectionDetails(entry.Id, 40_000m));
        collection.Post(Now.AddMinutes(1));
        collection.MarkReversed(Now.AddMinutes(2));
        var reversalId = Guid.CreateVersion7();
        var reversal = CustomerCollection.CreateReversal(
            reversalId, collection, CustomerCollection.GenerateCollectionNumber(Now, reversalId), Now);

        var movement = FinancialMovement.ForReversedCollectionAgainstOpening(
            collection, reversal, entry, Now);

        Assert.Equal(FinancialMovementKind.CustomerCollectionSettlementReversal, movement.Kind);
        Assert.Equal(40_000m, movement.SignedAmount);
        Assert.Equal(entry.Id, movement.FinancialOpeningEntryId);
        Assert.Equal(entry.Id, reversal.CustomerOpeningEntryId);
    }

    [Theory]
    [InlineData(FinancialOpeningEntryType.CustomerReceivable)]
    [InlineData(FinancialOpeningEntryType.FinancialAccountBalance)]
    public void PaymentMovement_RefusesAnOpeningThatIsNotASupplierPayable(
        FinancialOpeningEntryType type)
    {
        var entry = PostedOpening(type, 100_000m);
        var payment = CreatePayment(OpeningPaymentDetails(entry.Id, 40_000m));
        payment.Post(Now.AddMinutes(1));

        Assert.Throws<DomainRuleViolationException>(
            () => FinancialMovement.ForPostedPaymentAgainstOpening(payment, entry, Now));
    }

    [Theory]
    [InlineData(FinancialOpeningEntryType.SupplierPayable)]
    [InlineData(FinancialOpeningEntryType.FinancialAccountBalance)]
    public void CollectionMovement_RefusesAnOpeningThatIsNotACustomerReceivable(
        FinancialOpeningEntryType type)
    {
        var entry = PostedOpening(type, 100_000m);
        var collection = CreateCollection(OpeningCollectionDetails(entry.Id, 40_000m));
        collection.Post(Now.AddMinutes(1));

        Assert.Throws<DomainRuleViolationException>(
            () => FinancialMovement.ForPostedCollectionAgainstOpening(collection, entry, Now));
    }

    [Fact]
    public void SettlementMovement_RefusesADraftOrReversedOpening()
    {
        var draft = CreateOpening(FinancialOpeningEntryType.SupplierPayable, 100_000m, null);
        var draftPayment = CreatePayment(OpeningPaymentDetails(draft.Id, 40_000m));
        draftPayment.Post(Now.AddMinutes(1));

        Assert.Throws<DomainRuleViolationException>(
            () => FinancialMovement.ForPostedPaymentAgainstOpening(draftPayment, draft, Now));

        var reversed = PostedOpening(FinancialOpeningEntryType.SupplierPayable, 100_000m);
        reversed.MarkReversed(Now.AddMinutes(2));
        var reversedPayment = CreatePayment(OpeningPaymentDetails(reversed.Id, 40_000m));
        reversedPayment.Post(Now.AddMinutes(1));

        Assert.Throws<DomainRuleViolationException>(
            () => FinancialMovement.ForPostedPaymentAgainstOpening(reversedPayment, reversed, Now));
    }

    [Fact]
    public void SettlementMovement_RefusesAPaymentThatTargetsADifferentOpening()
    {
        var entry = PostedOpening(FinancialOpeningEntryType.SupplierPayable, 100_000m);
        var other = PostedOpening(FinancialOpeningEntryType.SupplierPayable, 100_000m);
        var payment = CreatePayment(OpeningPaymentDetails(other.Id, 40_000m));
        payment.Post(Now.AddMinutes(1));

        Assert.Throws<DomainRuleViolationException>(
            () => FinancialMovement.ForPostedPaymentAgainstOpening(payment, entry, Now));
    }

    [Fact]
    public void ExpenseMovementFactories_RefuseAPaymentThatTargetsAnOpening()
    {
        var entry = PostedOpening(FinancialOpeningEntryType.SupplierPayable, 100_000m);
        var payment = CreatePayment(OpeningPaymentDetails(entry.Id, 40_000m));
        payment.Post(Now.AddMinutes(1));
        var expense = PostedExpense();

        Assert.Throws<DomainRuleViolationException>(
            () => FinancialMovement.ForPostedPayment(payment, expense, Now));
    }

    private static SupplierPayment CreatePayment(SupplierPaymentDetails details)
    {
        var id = Guid.CreateVersion7();
        return SupplierPayment.CreateDraft(
            id, details, SupplierPayment.GeneratePaymentNumber(Now, id), Now);
    }

    private static CustomerCollection CreateCollection(CustomerCollectionDetails details)
    {
        var id = Guid.CreateVersion7();
        return CustomerCollection.CreateDraft(
            id, details, CustomerCollection.GenerateCollectionNumber(Now, id), Now);
    }

    private static FinancialOpeningEntry CreateOpening(
        FinancialOpeningEntryType type, decimal amount, Guid? projectId)
    {
        var id = Guid.CreateVersion7();
        var details = type == FinancialOpeningEntryType.FinancialAccountBalance
            ? new FinancialOpeningEntryDetails(type, null, AccountId, null, new DateOnly(2026, 1, 1),
                "Account opening", amount)
            : new FinancialOpeningEntryDetails(type, PartyId, null, projectId,
                new DateOnly(2026, 1, 1), "Party opening", amount);

        return FinancialOpeningEntry.CreateDraft(
            id, details, FinancialOpeningEntry.GenerateOpeningNumber(Now, id), Now);
    }

    private static FinancialOpeningEntry PostedOpening(
        FinancialOpeningEntryType type, decimal amount, Guid? projectId = null)
    {
        var entry = CreateOpening(type, amount, projectId);
        entry.Post(Now.AddMinutes(1));
        return entry;
    }

    private static Expense PostedExpense()
    {
        var expense = Expense.CreateDraft(
            ExpenseId,
            new ExpenseDetails(PartyId, null, new DateOnly(2026, 7, 30), "Cost", 100_000m),
            "EXP-TEST",
            Now);
        expense.Post(Now.AddMinutes(1));
        return expense;
    }

    private static SupplierPaymentDetails PaymentDetails(decimal amount) => new(
        ExpenseId, null, PartyId, AccountId, new DateOnly(2026, 7, 30), "Payment", amount);

    private static SupplierPaymentDetails OpeningPaymentDetails(Guid entryId, decimal amount) => new(
        null, entryId, PartyId, AccountId, new DateOnly(2026, 7, 30), "Opening payment", amount);

    private static CustomerCollectionDetails CollectionDetails(decimal amount) => new(
        ReceivableId, null, PartyId, AccountId, new DateOnly(2026, 7, 30), "Receipt", amount);

    private static CustomerCollectionDetails OpeningCollectionDetails(Guid entryId, decimal amount) =>
        new(null, entryId, PartyId, AccountId, new DateOnly(2026, 7, 30), "Opening receipt", amount);
}
