using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.UnitTests.Inventory;

public sealed class StockValuationOpeningTests
{
    private static readonly DateTime UtcNow = new(2026, 8, 7, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly DocumentDate = new(2026, 8, 7);

    [Fact]
    public void Draft_StartsUnvaluedAndCarriesNoQuantity()
    {
        var opening = CreateDraft();

        Assert.Equal(StockDocumentStatus.Draft, opening.Status);
        Assert.Equal(0m, opening.TotalValue);
        var line = Assert.Single(opening.Lines);
        Assert.Null(line.ValuedQuantity);
        Assert.Null(line.Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Line_RejectsAnOpeningUnitCostThatIsNotPositive(decimal unitCost)
    {
        Assert.Throws<DomainRuleViolationException>(() => CreateDraft(unitCost));
    }

    [Fact]
    public void Line_RejectsMoreThanSixDecimalPlaces()
    {
        Assert.Throws<DomainRuleViolationException>(() => CreateDraft(1.0000005m));
    }

    [Fact]
    public void Draft_RejectsTheSamePairTwice()
    {
        var productId = Guid.CreateVersion7();
        var warehouseId = Guid.CreateVersion7();

        Assert.Throws<DomainRuleViolationException>(() => StockValuationOpening.CreateDraft(
            Guid.CreateVersion7(),
            "SDA-1",
            new StockValuationOpeningDetails(
                DocumentDate,
                null,
                [
                    new StockValuationOpeningLineDetails(productId, warehouseId, 5m),
                    new StockValuationOpeningLineDetails(productId, warehouseId, 6m),
                ]),
            UtcNow));
    }

    [Fact]
    public void Draft_RequiresAtLeastOneLine()
    {
        Assert.Throws<DomainRuleViolationException>(() => StockValuationOpening.CreateDraft(
            Guid.CreateVersion7(),
            "SDA-1",
            new StockValuationOpeningDetails(DocumentDate, null, []),
            UtcNow));
    }

    [Fact]
    public void Post_FreezesTheQuantityAndValueEachLineActuallyValued()
    {
        var opening = CreateDraft();
        var line = opening.Lines.Single();

        opening.Post(Valuations(line.Id, 8m, 400m), UtcNow.AddMinutes(1));

        Assert.Equal(StockDocumentStatus.Posted, opening.Status);
        Assert.Equal(UtcNow.AddMinutes(1), opening.PostedAtUtc);
        Assert.Equal(8m, line.ValuedQuantity);
        Assert.Equal(400m, line.Value);
        Assert.Equal(400m, opening.TotalValue);
    }

    [Fact]
    public void Post_RefusesWhenALineHasNoValuation()
    {
        var opening = CreateDraft();

        Assert.Throws<DomainRuleViolationException>(() => opening.Post(
            Valuations(Guid.CreateVersion7(), 8m, 400m), UtcNow.AddMinutes(1)));
    }

    [Theory]
    [InlineData(0, 400)]
    [InlineData(8, 0)]
    public void Post_RefusesAValuationThatIsNotStrictlyPositive(decimal quantity, decimal value)
    {
        var opening = CreateDraft();

        Assert.Throws<DomainRuleViolationException>(() => opening.Post(
            Valuations(opening.Lines.Single().Id, quantity, value), UtcNow.AddMinutes(1)));
    }

    [Fact]
    public void Post_RefusesAValueBeyondTwoDecimalPlaces()
    {
        var opening = CreateDraft();

        Assert.Throws<DomainRuleViolationException>(() => opening.Post(
            Valuations(opening.Lines.Single().Id, 8m, 400.005m), UtcNow.AddMinutes(1)));
    }

    [Fact]
    public void PostedOpening_IsImmutableAndReversibleExactlyOnce()
    {
        var opening = CreateDraft();
        opening.Post(Valuations(opening.Lines.Single().Id, 8m, 400m), UtcNow.AddMinutes(1));

        Assert.Throws<DomainRuleViolationException>(() =>
            opening.Update(Details(), UtcNow.AddMinutes(2)));

        opening.MarkReversed(UtcNow.AddMinutes(3));
        Assert.Equal(StockDocumentStatus.Reversed, opening.Status);
        Assert.Equal(UtcNow.AddMinutes(3), opening.ReversedAtUtc);

        Assert.Throws<DomainRuleViolationException>(() =>
            opening.MarkReversed(UtcNow.AddMinutes(4)));
    }

    [Fact]
    public void DraftOpening_CannotBeReversed()
    {
        var opening = CreateDraft();

        Assert.Throws<DomainRuleViolationException>(() => opening.MarkReversed(UtcNow));
    }

    private static Dictionary<Guid, StockValuationOpeningLineValuation> Valuations(
        Guid lineId,
        decimal quantity,
        decimal value) =>
        new() { [lineId] = new StockValuationOpeningLineValuation(quantity, value) };

    private static StockValuationOpening CreateDraft(decimal openingUnitCost = 50m) =>
        StockValuationOpening.CreateDraft(
            Guid.CreateVersion7(), "SDA-1", Details(openingUnitCost), UtcNow);

    private static StockValuationOpeningDetails Details(decimal openingUnitCost = 50m) =>
        new(
            DocumentDate,
            "Açılış değerlemesi",
            [
                new StockValuationOpeningLineDetails(
                    Guid.CreateVersion7(), Guid.CreateVersion7(), openingUnitCost),
            ]);
}
