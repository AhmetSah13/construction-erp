using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.UnitTests.Inventory;

public sealed class StockMovementTests
{
    private static readonly DateTime PostedAt = new(2026, 8, 2, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly DocumentDate = new(2025, 12, 31);

    [Fact]
    public void Create_DerivesTheSignAndKeepsDocumentDateSeparateFromPostingTime()
    {
        var (product, unit, warehouse) = Masters(quantityScale: 3);

        var movement = Create(product, unit, warehouse, 12.345m, StockMovementDirection.Out);

        Assert.Equal(-12.345m, movement.SignedQuantity);
        Assert.Equal(DocumentDate, movement.DocumentDate);
        Assert.Equal(PostedAt, movement.PostedAtUtc);
        Assert.Equal(PostedAt, movement.CreatedAtUtc);
        Assert.False(movement.IsReversal);
    }

    [Fact]
    public void Create_RejectsQuantityBeyondTheUnitsScale()
    {
        var (product, unit, warehouse) = Masters(quantityScale: 2);

        Assert.Throws<DomainRuleViolationException>(() =>
            Create(product, unit, warehouse, 1.001m, StockMovementDirection.In));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_RejectsNonPositiveMagnitude(decimal quantity)
    {
        var (product, unit, warehouse) = Masters(quantityScale: 6);

        Assert.Throws<DomainRuleViolationException>(() =>
            Create(product, unit, warehouse, quantity, StockMovementDirection.In));
    }

    [Fact]
    public void CreateReversal_AppendsAnExactOppositeLinkedMovement()
    {
        var (product, unit, warehouse) = Masters(quantityScale: 3);
        var original = Create(product, unit, warehouse, 7.125m, StockMovementDirection.In);

        var reversal = StockMovement.CreateReversal(
            Guid.CreateVersion7(),
            original,
            StockMovementSourceType.Adjustment,
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            StockMovementSourceLeg.Primary,
            DocumentDate,
            PostedAt.AddMinutes(1));

        Assert.Equal(original.Id, reversal.ReversalOfStockMovementId);
        Assert.Equal(-original.SignedQuantity, reversal.SignedQuantity);
        Assert.Equal(StockMovementKind.Reversal, reversal.Kind);
    }

    [Fact]
    public void CreateReversal_RejectsReversingAReversal()
    {
        var (product, unit, warehouse) = Masters(quantityScale: 3);
        var original = Create(product, unit, warehouse, 7m, StockMovementDirection.In);
        var reversal = StockMovement.CreateReversal(
            Guid.CreateVersion7(), original, StockMovementSourceType.Adjustment,
            Guid.CreateVersion7(), Guid.CreateVersion7(), StockMovementSourceLeg.Primary,
            DocumentDate, PostedAt.AddMinutes(1));

        Assert.Throws<DomainRuleViolationException>(() => StockMovement.CreateReversal(
            Guid.CreateVersion7(), reversal, StockMovementSourceType.Adjustment,
            Guid.CreateVersion7(), Guid.CreateVersion7(), StockMovementSourceLeg.Primary,
            DocumentDate, PostedAt.AddMinutes(2)));
    }

    private static StockMovement Create(
        Product product,
        UnitOfMeasure unit,
        Warehouse warehouse,
        decimal quantity,
        StockMovementDirection direction) =>
        StockMovement.Create(
            Guid.CreateVersion7(), product, unit, warehouse, quantity, direction,
            StockMovementKind.CountAdjustment, StockMovementSourceType.Adjustment,
            Guid.CreateVersion7(), Guid.CreateVersion7(), StockMovementSourceLeg.Primary,
            DocumentDate, PostedAt);

    private static (Product Product, UnitOfMeasure Unit, Warehouse Warehouse) Masters(int quantityScale)
    {
        var unit = UnitOfMeasure.Create(
            new UnitOfMeasureDetails("KG", "Kilogram", quantityScale), PostedAt);
        var product = Product.Create(
            new ProductDetails("CEM", "Çimento", unit.Id), PostedAt);
        var warehouse = Warehouse.Create(new WarehouseDetails("TEST", "Test Deposu"), PostedAt);
        return (product, unit, warehouse);
    }
}
