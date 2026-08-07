using ConstructionERP.Domain.Common;

namespace ConstructionERP.Domain.Inventory;

/// <summary>
/// Where a value fact came from. Exactly parallel to <see cref="StockMovementSourceType"/>, but
/// for money rather than quantity.
/// </summary>
/// <remarks>
/// <see cref="OpeningValuation"/> and <see cref="OpeningValuationReversal"/> are the only sources
/// that value pre-existing quantity rather than accompanying a movement, which is what invariant
/// I4a turns into a database check constraint.
/// </remarks>
public enum StockCostEntrySource
{
    OpeningValuation,
    OpeningValuationReversal,
    OpeningStock,
    Adjustment,
    GoodsReceipt,
    SupplierReturn,
    ProjectIssue,
    ProjectReturn,
    MaterialSale,
    CustomerReturn,
    Reversal,
}

/// <summary>
/// An immutable, posted value fact in the Inventory ledger — what <see cref="StockMovement"/> is
/// for quantity (ADR-011 INV-06 section 2).
/// </summary>
/// <remarks>
/// <para>
/// On-hand value for a <c>(ProductId, WarehouseId)</c> pair is the sum of
/// <see cref="SignedCostValue"/>; the moving weighted average is that sum divided by the pair's
/// on-hand quantity. Neither is ever stored.
/// </para>
/// <para>
/// Entries are append-only. A correction appends an equal and opposite entry carrying the
/// <em>persisted</em> amount of the entry it reverses, never a recomputed one — a later purchase
/// must not be able to change what an earlier correction gives back.
/// </para>
/// </remarks>
public sealed class StockCostEntry
{
    public const int QuantityPrecision = 18;
    public const int QuantityScale = 6;
    public const int ValuePrecision = 18;
    public const int ValueScale = 2;
    public const string SupportedCurrency = "TRY";

    private StockCostEntry()
    {
        Currency = SupportedCurrency;
    }

    private StockCostEntry(
        Guid id,
        Guid? stockMovementId,
        Guid? stockValuationOpeningId,
        Guid productId,
        Guid warehouseId,
        decimal signedQuantity,
        decimal signedCostValue,
        StockCostEntrySource source,
        Guid? reversalOfStockCostEntryId,
        DateTime valuedAtUtc)
    {
        Id = id;
        StockMovementId = stockMovementId;
        StockValuationOpeningId = stockValuationOpeningId;
        ProductId = productId;
        WarehouseId = warehouseId;
        SignedQuantity = signedQuantity;
        SignedCostValue = signedCostValue;
        Currency = SupportedCurrency;
        Source = source;
        ReversalOfStockCostEntryId = reversalOfStockCostEntryId;
        ValuedAtUtc = valuedAtUtc;
    }

    public Guid Id { get; private set; }

    /// <summary>The movement this entry values, or null for an opening-valuation entry.</summary>
    public Guid? StockMovementId { get; private set; }

    /// <summary>The valuation opening this entry belongs to, or null for a movement entry.</summary>
    public Guid? StockValuationOpeningId { get; private set; }

    public Guid ProductId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public decimal SignedQuantity { get; private set; }

    /// <summary>
    /// Money, in <see cref="Currency"/>, at two decimals. Never opposite in sign to
    /// <see cref="SignedQuantity"/>; zero only when an outbound line rounds below a cent.
    /// </summary>
    public decimal SignedCostValue { get; private set; }

    public string Currency { get; private set; }
    public StockCostEntrySource Source { get; private set; }
    public Guid? ReversalOfStockCostEntryId { get; private set; }
    public DateTime ValuedAtUtc { get; private set; }

    public bool IsReversal => ReversalOfStockCostEntryId is not null;

    public bool IsOpeningValuation =>
        Source is StockCostEntrySource.OpeningValuation
            or StockCostEntrySource.OpeningValuationReversal;

    /// <summary>Values the quantity one posted <see cref="StockMovement"/> moved.</summary>
    /// <param name="costValue">
    /// The magnitude of the value moved, at two decimals. Signed here to match the movement, so a
    /// caller can never hand in a value that contradicts the direction of the quantity.
    /// </param>
    public static StockCostEntry ForMovement(
        Guid id,
        StockMovement movement,
        decimal costValue,
        StockCostEntrySource source)
    {
        ArgumentNullException.ThrowIfNull(movement);

        if (source is StockCostEntrySource.OpeningValuation
            or StockCostEntrySource.OpeningValuationReversal)
        {
            throw new DomainRuleViolationException(
                "An opening-valuation cost entry cannot reference a stock movement.");
        }

        ValidateIdentity(id);
        ValidateCostValue(costValue);
        EnsureUtc(movement.PostedAtUtc);

        return new StockCostEntry(
            id,
            movement.Id,
            stockValuationOpeningId: null,
            movement.ProductId,
            movement.WarehouseId,
            movement.SignedQuantity,
            movement.SignedQuantity < 0m ? -costValue : costValue,
            source,
            reversalOfStockCostEntryId: null,
            movement.PostedAtUtc);
    }

    /// <summary>
    /// Establishes the starting value of one <c>(ProductId, WarehouseId)</c> pair at the valuation
    /// cutover. References no movement: it values quantity that was posted before any cost existed.
    /// </summary>
    public static StockCostEntry ForOpeningValuation(
        Guid id,
        Guid stockValuationOpeningId,
        Guid productId,
        Guid warehouseId,
        decimal valuedQuantity,
        decimal value,
        DateTime valuedAtUtc)
    {
        ValidateIdentity(id);
        if (stockValuationOpeningId == Guid.Empty || productId == Guid.Empty
            || warehouseId == Guid.Empty)
        {
            throw new DomainRuleViolationException(
                "Opening valuation, product and warehouse identifiers are required.");
        }

        if (valuedQuantity <= 0m)
        {
            throw new DomainRuleViolationException(
                "An opening valuation entry requires a positive valued quantity.");
        }

        ValidateCostValue(value);
        if (value <= 0m)
        {
            throw new DomainRuleViolationException(
                "An opening valuation entry requires a value greater than zero.");
        }

        EnsureUtc(valuedAtUtc);

        return new StockCostEntry(
            id,
            stockMovementId: null,
            stockValuationOpeningId,
            productId,
            warehouseId,
            valuedQuantity,
            value,
            StockCostEntrySource.OpeningValuation,
            reversalOfStockCostEntryId: null,
            valuedAtUtc);
    }

    /// <summary>
    /// Appends the equal and opposite entry that cancels <paramref name="original"/>.
    /// </summary>
    /// <param name="stockMovement">
    /// The reversal movement this counter-entry accompanies, or null when the entry being
    /// reversed is an opening valuation.
    /// </param>
    /// <remarks>
    /// The amount is copied from the persisted original, never recomputed. Recomputing would let
    /// a purchase posted in between change what a correction gives back.
    /// </remarks>
    public static StockCostEntry CreateReversal(
        Guid id,
        StockCostEntry original,
        StockMovement? stockMovement,
        DateTime valuedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(original);
        ValidateIdentity(id);
        EnsureUtc(valuedAtUtc);

        if (original.IsReversal || original.Source == StockCostEntrySource.Reversal
            || original.Source == StockCostEntrySource.OpeningValuationReversal)
        {
            throw new DomainRuleViolationException("A reversal cost entry cannot be reversed.");
        }

        if (original.IsOpeningValuation != (stockMovement is null))
        {
            throw new DomainRuleViolationException(
                "Only an opening-valuation cost entry is reversed without a stock movement.");
        }

        if (stockMovement is not null
            && (stockMovement.ProductId != original.ProductId
                || stockMovement.WarehouseId != original.WarehouseId
                || stockMovement.SignedQuantity != -original.SignedQuantity))
        {
            throw new DomainRuleViolationException(
                "A reversal cost entry must match the movement it accompanies.");
        }

        return new StockCostEntry(
            id,
            stockMovement?.Id,
            original.StockValuationOpeningId,
            original.ProductId,
            original.WarehouseId,
            -original.SignedQuantity,
            -original.SignedCostValue,
            original.IsOpeningValuation
                ? StockCostEntrySource.OpeningValuationReversal
                : StockCostEntrySource.Reversal,
            original.Id,
            valuedAtUtc);
    }

    /// <summary>Rounds money the one way this system rounds money.</summary>
    public static decimal RoundValue(decimal value) =>
        decimal.Round(value, ValueScale, MidpointRounding.AwayFromZero);

    private static void ValidateCostValue(decimal costValue)
    {
        if (costValue < 0m)
        {
            throw new DomainRuleViolationException(
                "A cost entry magnitude cannot be negative; direction comes from the movement.");
        }

        if (RoundValue(costValue) != costValue)
        {
            throw new DomainRuleViolationException(
                $"A cost entry value must have at most {ValueScale} decimal places.");
        }
    }

    private static void ValidateIdentity(Guid id)
    {
        if (id == Guid.Empty)
        {
            throw new DomainRuleViolationException("Cost entry identifier is required.");
        }
    }

    private static void EnsureUtc(DateTime value)
    {
        if (value.Kind != DateTimeKind.Utc)
        {
            throw new DomainRuleViolationException("Cost entry timestamps must be UTC.");
        }
    }
}
