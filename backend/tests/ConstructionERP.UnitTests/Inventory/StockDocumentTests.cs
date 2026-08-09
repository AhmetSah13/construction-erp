using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.UnitTests.Inventory;

public sealed class StockDocumentTests
{
    private static readonly DateTime UtcNow = new(2026, 8, 2, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly DocumentDate = new(2026, 7, 31);

    [Fact]
    public void OpeningStock_RequiresInboundLines()
    {
        var details = Details(StockMovementDirection.Out) with
        {
            ReasonCode = StockAdjustmentReasonCode.OpeningBalance,
        };

        Assert.Throws<DomainRuleViolationException>(() =>
            StockDocument.CreateDraft(
                Guid.CreateVersion7(),
                "OPN-1",
                StockDocumentType.OpeningStock,
                details,
                UtcNow));
    }

    [Fact]
    public void OpeningStock_RequiresOpeningBalanceReason()
    {
        var details = Details(StockMovementDirection.In);

        Assert.Throws<DomainRuleViolationException>(() =>
            StockDocument.CreateDraft(
                Guid.CreateVersion7(),
                "OPN-1",
                StockDocumentType.OpeningStock,
                details,
                UtcNow));
    }

    [Fact]
    public void Adjustment_RejectsOpeningBalanceReason()
    {
        var details = Details(StockMovementDirection.In) with
        {
            ReasonCode = StockAdjustmentReasonCode.OpeningBalance,
        };

        Assert.Throws<DomainRuleViolationException>(() =>
            StockDocument.CreateDraft(
                Guid.CreateVersion7(),
                "ADJ-1",
                StockDocumentType.Adjustment,
                details,
                UtcNow));
    }

    [Fact]
    public void Draft_CanBePostedAndThenReversed()
    {
        var document = CreateAdjustment();

        document.Post(UtcNow.AddMinutes(1));
        document.MarkReversed(UtcNow.AddMinutes(2));

        Assert.Equal(StockDocumentStatus.Reversed, document.Status);
        Assert.Equal(UtcNow.AddMinutes(1), document.PostedAtUtc);
        Assert.Equal(UtcNow.AddMinutes(2), document.ReversedAtUtc);
    }

    [Fact]
    public void PostedDocument_CannotBeUpdated()
    {
        var document = CreateAdjustment();
        document.Post(UtcNow.AddMinutes(1));

        Assert.Throws<DomainRuleViolationException>(() =>
            document.Update(Details(StockMovementDirection.In), UtcNow.AddMinutes(2)));
    }

    [Fact]
    public void ReversedDocument_CannotBeReversedAgain()
    {
        var document = CreateAdjustment();
        document.Post(UtcNow.AddMinutes(1));
        document.MarkReversed(UtcNow.AddMinutes(2));

        Assert.Throws<DomainRuleViolationException>(() =>
            document.MarkReversed(UtcNow.AddMinutes(3)));
    }

    [Fact]
    public void OpeningStock_RequiresAUnitCostOnEveryLine()
    {
        var details = Details(StockMovementDirection.In) with
        {
            ReasonCode = StockAdjustmentReasonCode.OpeningBalance,
            Lines =
            [
                new StockDocumentLineDetails(
                    Guid.CreateVersion7(), Guid.CreateVersion7(), 2.5m,
                    StockMovementDirection.In, UnitCost: null),
            ],
        };

        Assert.Throws<DomainRuleViolationException>(() =>
            StockDocument.CreateDraft(
                Guid.CreateVersion7(),
                "OPN-1",
                StockDocumentType.OpeningStock,
                details,
                UtcNow));
    }

    [Fact]
    public void Adjustment_MayBeDraftedWithoutAUnitCost()
    {
        // Whether an inbound adjustment line needs a cost depends on whether valuation is active
        // when it posts, which a draft cannot know. The requirement lives at post time.
        var details = Details(StockMovementDirection.In) with
        {
            Lines =
            [
                new StockDocumentLineDetails(
                    Guid.CreateVersion7(), Guid.CreateVersion7(), 2.5m,
                    StockMovementDirection.In, UnitCost: null),
            ],
        };

        var document = StockDocument.CreateDraft(
            Guid.CreateVersion7(), "ADJ-1", StockDocumentType.Adjustment, details, UtcNow);

        Assert.Null(Assert.Single(document.Lines).UnitCost);
    }

    [Fact]
    public void OutboundLine_CannotCarryAUnitCost()
    {
        var details = Details(StockMovementDirection.Out) with
        {
            Lines =
            [
                new StockDocumentLineDetails(
                    Guid.CreateVersion7(), Guid.CreateVersion7(), 2.5m,
                    StockMovementDirection.Out, UnitCost: 10m),
            ],
        };

        Assert.Throws<DomainRuleViolationException>(() =>
            StockDocument.CreateDraft(
                Guid.CreateVersion7(), "ADJ-1", StockDocumentType.Adjustment, details, UtcNow));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1.0000005)]
    public void InboundLine_RejectsAnInvalidUnitCost(decimal unitCost)
    {
        var details = Details(StockMovementDirection.In) with
        {
            Lines =
            [
                new StockDocumentLineDetails(
                    Guid.CreateVersion7(), Guid.CreateVersion7(), 2.5m,
                    StockMovementDirection.In, unitCost),
            ],
        };

        Assert.Throws<DomainRuleViolationException>(() =>
            StockDocument.CreateDraft(
                Guid.CreateVersion7(), "ADJ-1", StockDocumentType.Adjustment, details, UtcNow));
    }

    private static StockDocument CreateAdjustment() =>
        StockDocument.CreateDraft(
            Guid.CreateVersion7(),
            "ADJ-1",
            StockDocumentType.Adjustment,
            Details(StockMovementDirection.Out),
            UtcNow);

    private static StockDocumentDetails Details(StockMovementDirection direction) =>
        new(
            DocumentDate,
            StockAdjustmentReasonCode.Correction,
            "Routine correction note",
            [
                new StockDocumentLineDetails(
                    Guid.CreateVersion7(),
                    Guid.CreateVersion7(),
                    2.5m,
                    direction,
                    direction == StockMovementDirection.In ? 12.5m : null),
            ]);
}
