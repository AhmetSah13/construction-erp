namespace ConstructionERP.Application.Inventory;

/// <summary>How the value ledger decides what one outbound or inbound movement is worth.</summary>
public enum StockCostBasis
{
    /// <summary>The caller knows the money: a receipt line total, a unit cost, a frozen credit.</summary>
    Explicit,

    /// <summary>
    /// The pair's on-hand value divided by its on-hand quantity, re-read under the posting locks.
    /// Outbound only.
    /// </summary>
    MovingAverage,
}

/// <summary>
/// What a posting path tells the value ledger about one movement it is writing.
/// </summary>
/// <remarks>
/// <para>
/// Supplied per movement rather than per document, because one document may mix inbound lines
/// that carry their own cost with outbound lines that consume the warehouse average.
/// </para>
/// <para>
/// Reversal movements need no intent: their value is copied from the persisted cost entry of the
/// movement they reverse.
/// </para>
/// </remarks>
public sealed record StockCostIntent
{
    private StockCostIntent(StockCostBasis basis, decimal? value)
    {
        Basis = basis;
        Value = value;
    }

    public StockCostBasis Basis { get; }

    /// <summary>The money magnitude, at two decimals. Only set for <see cref="StockCostBasis.Explicit"/>.</summary>
    public decimal? Value { get; }

    public static StockCostIntent MovingAverage { get; } = new(StockCostBasis.MovingAverage, null);

    public static StockCostIntent Explicit(decimal value) =>
        new(StockCostBasis.Explicit, value);
}

/// <summary>
/// On-hand quantity and the value backing it, for one product and warehouse.
/// </summary>
/// <remarks>
/// <c>AverageUnitCost</c> is value divided by quantity, rounded for display only, and null at zero
/// quantity. Posting uses the unrounded quotient; nothing multiplies the figure reported here.
/// </remarks>
public sealed record StockValueResponse(
    Guid ProductId,
    string ProductCode,
    string ProductName,
    Guid UnitOfMeasureId,
    string UnitOfMeasureCode,
    int QuantityScale,
    Guid WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    decimal OnHandQuantity,
    decimal OnHandValue,
    string Currency,
    decimal? AverageUnitCost);

public sealed record StockValueQuery(
    Guid? ProductId = null,
    Guid? WarehouseId = null,
    DateTime? AsOfUtc = null,
    bool? IncludeZero = null);

public sealed record StockValueCriteria(
    Guid? ProductId,
    Guid? WarehouseId,
    DateTime? AsOfUtc,
    bool IncludeZero);
