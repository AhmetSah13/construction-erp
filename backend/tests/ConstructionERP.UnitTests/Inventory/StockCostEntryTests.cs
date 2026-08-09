using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.UnitTests.Inventory;

public sealed class StockCostEntryTests
{
    private static readonly DateTime PostedAt = new(2026, 8, 7, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly DocumentDate = new(2026, 8, 6);

    [Fact]
    public void ForMovement_TakesItsSignFromTheMovementRatherThanTheCaller()
    {
        var outbound = Movement(4m, StockMovementDirection.Out);

        var entry = StockCostEntry.ForMovement(
            Guid.CreateVersion7(), outbound, 250.75m, StockCostEntrySource.SupplierReturn);

        Assert.Equal(-250.75m, entry.SignedCostValue);
        Assert.Equal(-4m, entry.SignedQuantity);
        Assert.Equal(outbound.Id, entry.StockMovementId);
        Assert.Null(entry.StockValuationOpeningId);
        Assert.Equal(StockCostEntry.SupportedCurrency, entry.Currency);
        Assert.Equal(outbound.PostedAtUtc, entry.ValuedAtUtc);
        Assert.False(entry.IsReversal);
    }

    [Fact]
    public void ForMovement_RejectsMoreThanTwoDecimalPlaces()
    {
        var inbound = Movement(3m, StockMovementDirection.In);

        Assert.Throws<DomainRuleViolationException>(() => StockCostEntry.ForMovement(
            Guid.CreateVersion7(), inbound, 10.005m, StockCostEntrySource.GoodsReceipt));
    }

    [Fact]
    public void ForMovement_RejectsANegativeMagnitudeBecauseDirectionComesFromTheMovement()
    {
        var inbound = Movement(3m, StockMovementDirection.In);

        Assert.Throws<DomainRuleViolationException>(() => StockCostEntry.ForMovement(
            Guid.CreateVersion7(), inbound, -1m, StockCostEntrySource.GoodsReceipt));
    }

    [Fact]
    public void ForMovement_RefusesToClaimAnOpeningValuationSource()
    {
        var inbound = Movement(3m, StockMovementDirection.In);

        Assert.Throws<DomainRuleViolationException>(() => StockCostEntry.ForMovement(
            Guid.CreateVersion7(), inbound, 30m, StockCostEntrySource.OpeningValuation));
    }

    [Fact]
    public void ForOpeningValuation_ReferencesADocumentAndNoMovement()
    {
        var entry = OpeningValuation(quantity: 12m, value: 600m);

        Assert.Null(entry.StockMovementId);
        Assert.NotNull(entry.StockValuationOpeningId);
        Assert.True(entry.IsOpeningValuation);
        Assert.Equal(12m, entry.SignedQuantity);
        Assert.Equal(600m, entry.SignedCostValue);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void ForOpeningValuation_RejectsAValueThatIsNotPositive(decimal value)
    {
        // Stock valued at nothing could never be issued afterwards, because issuing at zero cost
        // is itself refused. It must not be creatable in the first place.
        Assert.Throws<DomainRuleViolationException>(() =>
            OpeningValuation(quantity: 12m, value: value));
    }

    [Fact]
    public void CreateReversal_CopiesThePersistedAmountRatherThanRecomputingIt()
    {
        var inbound = Movement(10m, StockMovementDirection.In);
        var original = StockCostEntry.ForMovement(
            Guid.CreateVersion7(), inbound, 999.99m, StockCostEntrySource.GoodsReceipt);
        var counter = StockMovement.CreateReversal(
            Guid.CreateVersion7(),
            inbound,
            StockMovementSourceType.PurchaseReceipt,
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            StockMovementSourceLeg.Primary,
            DocumentDate,
            PostedAt.AddMinutes(1));

        var reversal = StockCostEntry.CreateReversal(
            Guid.CreateVersion7(), original, counter, PostedAt.AddMinutes(1));

        Assert.Equal(-999.99m, reversal.SignedCostValue);
        Assert.Equal(-10m, reversal.SignedQuantity);
        Assert.Equal(original.Id, reversal.ReversalOfStockCostEntryId);
        Assert.Equal(StockCostEntrySource.Reversal, reversal.Source);
        Assert.Equal(counter.Id, reversal.StockMovementId);
    }

    [Fact]
    public void CreateReversal_OfAnOpeningValuationCarriesNoMovementAndItsOwnSource()
    {
        var original = OpeningValuation(quantity: 4m, value: 80m);

        var reversal = StockCostEntry.CreateReversal(
            Guid.CreateVersion7(), original, stockMovement: null, PostedAt.AddMinutes(1));

        Assert.Null(reversal.StockMovementId);
        Assert.Equal(original.StockValuationOpeningId, reversal.StockValuationOpeningId);
        Assert.Equal(StockCostEntrySource.OpeningValuationReversal, reversal.Source);
        Assert.Equal(-80m, reversal.SignedCostValue);
        Assert.Equal(-4m, reversal.SignedQuantity);
    }

    [Fact]
    public void CreateReversal_RejectsAMovementThatDoesNotMatchTheEntryItCancels()
    {
        var inbound = Movement(10m, StockMovementDirection.In);
        var original = StockCostEntry.ForMovement(
            Guid.CreateVersion7(), inbound, 100m, StockCostEntrySource.GoodsReceipt);
        var unrelated = Movement(3m, StockMovementDirection.Out);

        Assert.Throws<DomainRuleViolationException>(() => StockCostEntry.CreateReversal(
            Guid.CreateVersion7(), original, unrelated, PostedAt.AddMinutes(1)));
    }

    [Fact]
    public void CreateReversal_RejectsReversingAReversal()
    {
        var original = OpeningValuation(quantity: 4m, value: 80m);
        var reversal = StockCostEntry.CreateReversal(
            Guid.CreateVersion7(), original, stockMovement: null, PostedAt.AddMinutes(1));

        Assert.Throws<DomainRuleViolationException>(() => StockCostEntry.CreateReversal(
            Guid.CreateVersion7(), reversal, stockMovement: null, PostedAt.AddMinutes(2)));
    }

    [Fact]
    public void CreateReversal_RequiresAMovementForAMovementEntryAndNoneForAnOpeningEntry()
    {
        var opening = OpeningValuation(quantity: 4m, value: 80m);
        var inbound = Movement(10m, StockMovementDirection.In);
        var movementEntry = StockCostEntry.ForMovement(
            Guid.CreateVersion7(), inbound, 100m, StockCostEntrySource.GoodsReceipt);
        var counter = StockMovement.CreateReversal(
            Guid.CreateVersion7(),
            inbound,
            StockMovementSourceType.PurchaseReceipt,
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            StockMovementSourceLeg.Primary,
            DocumentDate,
            PostedAt.AddMinutes(1));

        Assert.Throws<DomainRuleViolationException>(() => StockCostEntry.CreateReversal(
            Guid.CreateVersion7(), opening, counter, PostedAt.AddMinutes(1)));
        Assert.Throws<DomainRuleViolationException>(() => StockCostEntry.CreateReversal(
            Guid.CreateVersion7(), movementEntry, stockMovement: null, PostedAt.AddMinutes(1)));
    }

    [Theory]
    [InlineData("0.005", "0.01")]
    [InlineData("-0.005", "-0.01")]
    [InlineData("2.344", "2.34")]
    [InlineData("2.345", "2.35")]
    public void RoundValue_RoundsMidpointsAwayFromZero(string input, string expected)
    {
        Assert.Equal(
            decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            StockCostEntry.RoundValue(
                decimal.Parse(input, System.Globalization.CultureInfo.InvariantCulture)));
    }

    private static StockCostEntry OpeningValuation(decimal quantity, decimal value) =>
        StockCostEntry.ForOpeningValuation(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            quantity,
            value,
            PostedAt);

    private static StockMovement Movement(decimal quantity, StockMovementDirection direction)
    {
        var unit = UnitOfMeasure.Create(new UnitOfMeasureDetails("U-COST", "Cost unit", 6), PostedAt);
        var product = Product.Create(new ProductDetails("P-COST", "Cost product", unit.Id), PostedAt);
        var warehouse = Warehouse.Create(new WarehouseDetails("W-COST", "Cost warehouse"), PostedAt);

        return StockMovement.Create(
            Guid.CreateVersion7(),
            product,
            unit,
            warehouse,
            quantity,
            direction,
            StockMovementKind.Purchase,
            StockMovementSourceType.PurchaseReceipt,
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            StockMovementSourceLeg.Primary,
            DocumentDate,
            PostedAt);
    }
}
