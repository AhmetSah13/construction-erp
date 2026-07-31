using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Finance;

namespace ConstructionERP.UnitTests.Finance;

public sealed class CustomerFinanceTests
{
    private static readonly DateTime Now = new(2026, 7, 30, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Guid CustomerId = Guid.Parse("0198f2d0-0000-7000-8000-000000000401");
    private static readonly Guid AccountId = Guid.Parse("0198f2d0-0000-7000-8000-000000000402");

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Receivable_RejectsNonPositiveAmount(decimal amount)
    {
        Assert.Throws<DomainRuleViolationException>(() => CreateReceivable(amount));
    }

    [Fact]
    public void Receivable_RejectsDueDateBeforeReceivableDate()
    {
        var details = ReceivableDetails(100m) with { DueDate = new DateOnly(2026, 7, 29) };

        Assert.Throws<DomainRuleViolationException>(() => CustomerReceivable.CreateDraft(
            Guid.CreateVersion7(), details, "REC-TEST", Now));
    }

    [Fact]
    public void DraftReceivable_CanBeUpdatedButCannotBeReversed()
    {
        var receivable = CreateReceivable(1_000m);

        receivable.Update(ReceivableDetails(750m) with { Description = "Updated" }, Now.AddMinutes(1));

        Assert.Equal(750m, receivable.Amount);
        Assert.Equal("Updated", receivable.Description);
        Assert.Throws<DomainRuleViolationException>(() => receivable.MarkReversed(Now.AddMinutes(2)));
    }

    [Fact]
    public void PostedReceivable_IsImmutableAndProducesReceivableMovement()
    {
        var receivable = CreateReceivable(1_000m);
        receivable.Post(Now.AddMinutes(1));

        Assert.Throws<DomainRuleViolationException>(() =>
            receivable.Update(ReceivableDetails(500m), Now.AddMinutes(2)));

        var movement = FinancialMovement.ForPostedReceivable(receivable, Now.AddMinutes(1));
        Assert.Equal(FinancialPositionType.Receivable, movement.PositionType);
        Assert.Equal(FinancialMovementKind.CustomerReceivable, movement.Kind);
        Assert.Equal(1_000m, movement.SignedAmount);
        Assert.Null(movement.ExpenseId);
    }

    [Fact]
    public void ReceivableReversal_IsAnOppositeAppendOnlyMovement()
    {
        var receivable = CreateReceivable(1_000m);
        receivable.Post(Now.AddMinutes(1));
        receivable.MarkReversed(Now.AddMinutes(2));
        var reversalId = Guid.CreateVersion7();
        var reversal = CustomerReceivable.CreateReversal(
            reversalId, receivable, CustomerReceivable.GenerateReceivableNumber(Now, reversalId), Now);

        var movement = FinancialMovement.ForReversedReceivable(receivable, reversal, Now);

        Assert.Equal(receivable.Id, reversal.ReversalOfReceivableId);
        Assert.Equal(-1_000m, movement.SignedAmount);
        Assert.Equal(reversal.Id, movement.CustomerReceivableId);
        Assert.Throws<DomainRuleViolationException>(() => receivable.MarkReversed(Now.AddHours(1)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Collection_RejectsNonPositiveAmount(decimal amount)
    {
        var receivable = CreatePostedReceivable(1_000m);
        Assert.Throws<DomainRuleViolationException>(() => CreateCollection(receivable, amount));
    }

    [Fact]
    public void DraftCollection_CanBeUpdatedButCannotBeReversed()
    {
        var receivable = CreatePostedReceivable(1_000m);
        var collection = CreateCollection(receivable, 400m);

        collection.Update(CollectionDetails(receivable.Id, 250m) with { Description = "Updated" },
            Now.AddMinutes(1));

        Assert.Equal(250m, collection.Amount);
        Assert.Equal("Updated", collection.Description);
        Assert.Throws<DomainRuleViolationException>(() => collection.MarkReversed(Now.AddMinutes(2)));
    }

    [Fact]
    public void PostedCollection_IsImmutableAndProducesCashInflowMovement()
    {
        var receivable = CreatePostedReceivable(1_000m);
        var collection = CreateCollection(receivable, 400m);
        collection.Post(Now.AddMinutes(2));

        Assert.Throws<DomainRuleViolationException>(() => collection.Update(
            CollectionDetails(receivable.Id, 200m), Now.AddMinutes(3)));

        var movement = FinancialMovement.ForPostedCollection(collection, receivable, Now);
        Assert.Equal(FinancialPositionType.Receivable, movement.PositionType);
        Assert.Equal(FinancialMovementKind.CustomerCollectionSettlement, movement.Kind);
        Assert.Equal(-400m, movement.SignedAmount);
        Assert.Equal(AccountId, movement.FinancialAccountId);
    }

    [Fact]
    public void CollectionReversal_RestoresReceivableAndCashPosition()
    {
        var receivable = CreatePostedReceivable(1_000m);
        var collection = CreateCollection(receivable, 400m);
        collection.Post(Now.AddMinutes(1));
        collection.MarkReversed(Now.AddMinutes(2));
        var reversalId = Guid.CreateVersion7();
        var reversal = CustomerCollection.CreateReversal(
            reversalId, collection, CustomerCollection.GenerateCollectionNumber(Now, reversalId), Now);

        var movement = FinancialMovement.ForReversedCollection(collection, reversal, receivable, Now);

        Assert.Equal(collection.Id, reversal.ReversalOfCollectionId);
        Assert.Equal(400m, movement.SignedAmount);
        Assert.Equal(reversal.Id, movement.CustomerCollectionId);
        Assert.Throws<DomainRuleViolationException>(() => collection.MarkReversed(Now.AddHours(1)));
    }

    private static CustomerReceivable CreateReceivable(decimal amount)
    {
        var id = Guid.CreateVersion7();
        return CustomerReceivable.CreateDraft(id, ReceivableDetails(amount),
            CustomerReceivable.GenerateReceivableNumber(Now, id), Now);
    }

    private static CustomerReceivable CreatePostedReceivable(decimal amount)
    {
        var receivable = CreateReceivable(amount);
        receivable.Post(Now.AddMinutes(1));
        return receivable;
    }

    private static CustomerCollection CreateCollection(CustomerReceivable receivable, decimal amount)
    {
        var id = Guid.CreateVersion7();
        return CustomerCollection.CreateDraft(id, CollectionDetails(receivable.Id, amount),
            CustomerCollection.GenerateCollectionNumber(Now, id), Now);
    }

    private static CustomerReceivableDetails ReceivableDetails(decimal amount) => new(
        CustomerId, null, new DateOnly(2026, 7, 30), new DateOnly(2026, 8, 30),
        "Progress billing", amount);

    private static CustomerCollectionDetails CollectionDetails(Guid receivableId, decimal amount) =>
        new(receivableId, null, CustomerId, AccountId, new DateOnly(2026, 7, 30), "Bank receipt", amount);
}
