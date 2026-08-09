using ConstructionERP.Domain.Common;

namespace ConstructionERP.Domain.Inventory;

/// <summary>
/// The operator-authored boundary that moves the system from <em>unvalued</em> to <em>valued</em>
/// (ADR-011 INV-06 section 3).
/// </summary>
/// <remarks>
/// <para>
/// Legacy quantity was posted before any cost was captured. Those costs are never fabricated:
/// instead one document states, per <c>(ProductId, WarehouseId)</c> pair with stock on hand, the
/// opening unit cost a human asserts. Its <c>PostedAtUtc</c> <em>is</em> the cutover instant;
/// there is no mutable global state row.
/// </para>
/// <para>
/// At most one active Posted document may exist (invariant I9). It may be reversed only while no
/// movement-linked cost entry depends on it, after which a corrected opening may be posted.
/// </para>
/// </remarks>
public sealed class StockValuationOpening
{
    public const int DocumentNumberMaxLength = 40;
    public const int NoteMaxLength = 1000;
    public const string SupportedCurrency = "TRY";

    private readonly List<StockValuationOpeningLine> _lines = [];

    private StockValuationOpening()
    {
        DocumentNumber = string.Empty;
        Currency = SupportedCurrency;
    }

    private StockValuationOpening(
        Guid id,
        string documentNumber,
        StockValuationOpeningDetails details,
        DateTime utcNow)
    {
        if (id == Guid.Empty)
        {
            throw new DomainRuleViolationException("Valuation opening identifier is required.");
        }

        Id = id;
        DocumentNumber = TextField.Required(
            documentNumber, DocumentNumberMaxLength, "Document number");
        Currency = SupportedCurrency;
        Status = StockDocumentStatus.Draft;
        CreatedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;

        Apply(details);
    }

    public Guid Id { get; private set; }
    public string DocumentNumber { get; private set; }
    public DateOnly DocumentDate { get; private set; }
    public string Currency { get; private set; }
    public string? Note { get; private set; }
    public StockDocumentStatus Status { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public DateTime? PostedAtUtc { get; private set; }
    public DateTime? ReversedAtUtc { get; private set; }
    public IReadOnlyCollection<StockValuationOpeningLine> Lines => _lines;

    /// <summary>The value this document established, once posted.</summary>
    public decimal TotalValue => _lines.Sum(line => line.Value ?? 0m);

    public static StockValuationOpening CreateDraft(
        Guid id,
        string documentNumber,
        StockValuationOpeningDetails details,
        DateTime utcNow) =>
        new(id, documentNumber, details, utcNow);

    public void Update(StockValuationOpeningDetails details, DateTime utcNow)
    {
        EnsureDraft();
        Apply(details);
        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Freezes the document with the quantity each pair actually held and the value that quantity
    /// was worth, both decided under the exclusive valuation lock.
    /// </summary>
    /// <param name="valuationByLineId">
    /// Valued quantity and value per line. Every line must appear: a posted opening line without
    /// its audited figures could not be reversed for the value it established.
    /// </param>
    public void Post(
        IReadOnlyDictionary<Guid, StockValuationOpeningLineValuation> valuationByLineId,
        DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(valuationByLineId);
        EnsureDraft();

        foreach (var line in _lines)
        {
            if (!valuationByLineId.TryGetValue(line.Id, out var valuation))
            {
                throw new DomainRuleViolationException(
                    "Every valuation opening line needs a valued quantity before posting.");
            }

            line.ApplyValuation(valuation.ValuedQuantity, valuation.Value);
        }

        Status = StockDocumentStatus.Posted;
        PostedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
    }

    public void MarkReversed(DateTime utcNow)
    {
        if (Status != StockDocumentStatus.Posted)
        {
            throw new DomainRuleViolationException(
                "Only a posted valuation opening can be reversed.");
        }

        Status = StockDocumentStatus.Reversed;
        ReversedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
    }

    public static string GenerateDocumentNumber(DateTime utcNow, Guid id)
    {
        var hex = id.ToString("N").ToUpperInvariant();
        return $"SDA-{utcNow:yyyyMMdd}-{hex[^12..]}";
    }

    private void Apply(StockValuationOpeningDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);

        if (details.Lines.Count == 0)
        {
            throw new DomainRuleViolationException(
                "At least one valuation opening line is required.");
        }

        if (details.Lines
                .Select(line => (line.ProductId, line.WarehouseId))
                .Distinct()
                .Count() != details.Lines.Count)
        {
            throw new DomainRuleViolationException(
                "A product and warehouse pair can appear only once in a valuation opening.");
        }

        DocumentDate = details.DocumentDate;
        Note = TextField.Optional(details.Note, NoteMaxLength, "Note");

        _lines.Clear();
        foreach (var line in details.Lines)
        {
            _lines.Add(StockValuationOpeningLine.Create(Guid.CreateVersion7(), Id, line));
        }
    }

    private void EnsureDraft()
    {
        if (Status != StockDocumentStatus.Draft)
        {
            throw new DomainRuleViolationException(
                "Only a draft valuation opening can be modified.");
        }
    }
}

public sealed class StockValuationOpeningLine
{
    private StockValuationOpeningLine()
    {
    }

    private StockValuationOpeningLine(
        Guid id,
        Guid stockValuationOpeningId,
        Guid productId,
        Guid warehouseId,
        decimal openingUnitCost)
    {
        Id = id;
        StockValuationOpeningId = stockValuationOpeningId;
        ProductId = productId;
        WarehouseId = warehouseId;
        OpeningUnitCost = openingUnitCost;
    }

    public Guid Id { get; private set; }
    public Guid StockValuationOpeningId { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid WarehouseId { get; private set; }

    /// <summary>
    /// What the operator asserts one base unit of this pair's stock is worth. A UI may prefill it
    /// from the last purchase for the operator to confirm; nothing derives it silently.
    /// </summary>
    public decimal OpeningUnitCost { get; private set; }

    /// <summary>
    /// The quantity actually on hand when this document posted. Read from the ledger under lock,
    /// never supplied by the operator: a drafted quantity would be stale by post time.
    /// </summary>
    public decimal? ValuedQuantity { get; private set; }

    /// <summary>The money that quantity was worth. Both are audit facts, immutable once posted.</summary>
    public decimal? Value { get; private set; }

    public static StockValuationOpeningLine Create(
        Guid id,
        Guid stockValuationOpeningId,
        StockValuationOpeningLineDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);

        if (id == Guid.Empty || stockValuationOpeningId == Guid.Empty
            || details.ProductId == Guid.Empty || details.WarehouseId == Guid.Empty)
        {
            throw new DomainRuleViolationException(
                "Valuation opening line identifiers are required.");
        }

        // The same rule GoodsReceiptLine.UnitPrice already applies. Zero is refused rather than
        // rounded away: it would create permanently un-issuable stock, because issuing at zero
        // cost is itself refused.
        GoodsReceiptLine.ValidateUnitPrice(details.OpeningUnitCost);

        return new StockValuationOpeningLine(
            id,
            stockValuationOpeningId,
            details.ProductId,
            details.WarehouseId,
            details.OpeningUnitCost);
    }

    internal void ApplyValuation(decimal valuedQuantity, decimal value)
    {
        if (valuedQuantity <= 0m)
        {
            throw new DomainRuleViolationException(
                "A valued opening line requires a positive quantity.");
        }

        if (value <= 0m)
        {
            throw new DomainRuleViolationException(
                "A valued opening line requires a value greater than zero.");
        }

        if (StockCostEntry.RoundValue(value) != value)
        {
            throw new DomainRuleViolationException(
                $"An opening value must have at most {StockCostEntry.ValueScale} decimal places.");
        }

        ValuedQuantity = valuedQuantity;
        Value = value;
    }
}

public sealed record StockValuationOpeningDetails(
    DateOnly DocumentDate,
    string? Note,
    IReadOnlyList<StockValuationOpeningLineDetails> Lines);

public sealed record StockValuationOpeningLineDetails(
    Guid ProductId,
    Guid WarehouseId,
    decimal OpeningUnitCost);

/// <summary>What one opening line was found to hold, decided under the exclusive valuation lock.</summary>
public sealed record StockValuationOpeningLineValuation(decimal ValuedQuantity, decimal Value);
