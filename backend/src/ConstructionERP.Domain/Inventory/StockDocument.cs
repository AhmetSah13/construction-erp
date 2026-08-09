using ConstructionERP.Domain.Common;

namespace ConstructionERP.Domain.Inventory;

public sealed class StockDocument
{
    public const int DocumentNumberMaxLength = 40;
    public const int NoteMaxLength = 1000;

    private readonly List<StockDocumentLine> _lines = [];

    private StockDocument()
    {
        DocumentNumber = string.Empty;
        Note = string.Empty;
    }

    private StockDocument(
        Guid id,
        string documentNumber,
        StockDocumentType type,
        StockDocumentDetails details,
        DateTime utcNow)
    {
        Id = id;
        DocumentNumber = TextField.Required(
            documentNumber, DocumentNumberMaxLength, "Document number");
        Type = type;
        Status = StockDocumentStatus.Draft;
        CreatedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
        Note = string.Empty;

        Apply(details, utcNow);
    }

    public Guid Id { get; private set; }
    public string DocumentNumber { get; private set; }
    public StockDocumentType Type { get; private set; }
    public DateOnly DocumentDate { get; private set; }
    public StockAdjustmentReasonCode ReasonCode { get; private set; }
    public string Note { get; private set; }
    public StockDocumentStatus Status { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public DateTime? PostedAtUtc { get; private set; }
    public DateTime? ReversedAtUtc { get; private set; }

    public IReadOnlyCollection<StockDocumentLine> Lines => _lines;

    public static StockDocument CreateDraft(
        Guid id,
        string documentNumber,
        StockDocumentType type,
        StockDocumentDetails details,
        DateTime utcNow) =>
        new(id, documentNumber, type, details, utcNow);

    public void Update(StockDocumentDetails details, DateTime utcNow)
    {
        EnsureDraft();

        Apply(details, utcNow);
        UpdatedAtUtc = utcNow;
    }

    public void Post(DateTime utcNow)
    {
        EnsureDraft();

        Status = StockDocumentStatus.Posted;
        PostedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
    }

    public void MarkReversed(DateTime utcNow)
    {
        if (Status == StockDocumentStatus.Draft)
        {
            throw new DomainRuleViolationException("A draft stock document cannot be reversed.");
        }

        if (Status == StockDocumentStatus.Reversed)
        {
            throw new DomainRuleViolationException("This stock document has already been reversed.");
        }

        if (Status != StockDocumentStatus.Posted)
        {
            throw new DomainRuleViolationException("Only a posted stock document can be reversed.");
        }

        Status = StockDocumentStatus.Reversed;
        ReversedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
    }

    public static string GenerateDocumentNumber(
        StockDocumentType type,
        DateTime utcNow,
        Guid id)
    {
        var prefix = type == StockDocumentType.OpeningStock ? "OPN" : "ADJ";
        var hex = id.ToString("N").ToUpperInvariant();
        return $"{prefix}-{utcNow:yyyyMMdd}-{hex[^12..]}";
    }

    private void Apply(StockDocumentDetails details, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(details);

        if (Type == StockDocumentType.OpeningStock
            && details.ReasonCode != StockAdjustmentReasonCode.OpeningBalance)
        {
            throw new DomainRuleViolationException(
                "Opening stock documents require the OpeningBalance reason code.");
        }

        if (Type == StockDocumentType.Adjustment
            && details.ReasonCode == StockAdjustmentReasonCode.OpeningBalance)
        {
            throw new DomainRuleViolationException(
                "OpeningBalance cannot be used for adjustment documents.");
        }

        if (details.Lines.Count == 0)
        {
            throw new DomainRuleViolationException("At least one stock document line is required.");
        }

        DocumentDate = details.DocumentDate;
        ReasonCode = details.ReasonCode;
        Note = TextField.Required(details.Note, NoteMaxLength, "Note");

        _lines.Clear();
        foreach (var line in details.Lines)
        {
            _lines.Add(StockDocumentLine.Create(
                Guid.CreateVersion7(),
                Id,
                Type,
                line,
                utcNow));
        }
    }

    private void EnsureDraft()
    {
        if (Status != StockDocumentStatus.Draft)
        {
            throw new DomainRuleViolationException("Only a draft stock document can be modified.");
        }
    }
}

public sealed class StockDocumentLine
{
    private StockDocumentLine()
    {
    }

    private StockDocumentLine(
        Guid id,
        Guid stockDocumentId,
        Guid productId,
        Guid warehouseId,
        decimal quantity,
        StockMovementDirection direction,
        decimal? unitCost)
    {
        Id = id;
        StockDocumentId = stockDocumentId;
        ProductId = productId;
        WarehouseId = warehouseId;
        Quantity = quantity;
        Direction = direction;
        UnitCost = unitCost;
    }

    public Guid Id { get; private set; }
    public Guid StockDocumentId { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public decimal Quantity { get; private set; }
    public StockMovementDirection Direction { get; private set; }

    /// <summary>
    /// What one base unit of this inbound line costs (ADR-011 INV-06 section 4).
    /// </summary>
    /// <remarks>
    /// Nullable in the database because rows written before valuation existed have no cost and
    /// are never backfilled. The application requires it on every new opening-stock line and, once
    /// valuation is active, on every inbound adjustment line at post time. Outbound lines never
    /// carry one: they consume value at the pair's current average.
    /// </remarks>
    public decimal? UnitCost { get; private set; }

    public static StockDocumentLine Create(
        Guid id,
        Guid stockDocumentId,
        StockDocumentType documentType,
        StockDocumentLineDetails details,
        DateTime utcNow)
    {
        _ = utcNow;
        ArgumentNullException.ThrowIfNull(details);

        if (stockDocumentId == Guid.Empty || details.ProductId == Guid.Empty
            || details.WarehouseId == Guid.Empty)
        {
            throw new DomainRuleViolationException(
                "Stock document line identifiers are required.");
        }

        if (documentType == StockDocumentType.OpeningStock
            && details.Direction != StockMovementDirection.In)
        {
            throw new DomainRuleViolationException("Opening stock lines must increase stock.");
        }

        StockMovement.ValidateQuantity(details.Quantity, StockMovement.QuantityScale);

        if (details.UnitCost is { } unitCost)
        {
            if (details.Direction != StockMovementDirection.In)
            {
                throw new DomainRuleViolationException(
                    "An outbound stock document line cannot carry a unit cost; it consumes the "
                    + "warehouse average.");
            }

            GoodsReceiptLine.ValidateUnitPrice(unitCost);
        }
        else if (documentType == StockDocumentType.OpeningStock)
        {
            // Adjustments may still be drafted without a cost — whether one is required depends on
            // whether valuation is active at post time, which a draft cannot know. An opening-stock
            // document is always a new inbound, so its cost is required outright.
            throw new DomainRuleViolationException(
                "An opening stock line requires a unit cost.");
        }

        return new StockDocumentLine(
            id,
            stockDocumentId,
            details.ProductId,
            details.WarehouseId,
            details.Quantity,
            details.Direction,
            details.UnitCost);
    }
}

public sealed record StockDocumentDetails(
    DateOnly DocumentDate,
    StockAdjustmentReasonCode ReasonCode,
    string? Note,
    IReadOnlyList<StockDocumentLineDetails> Lines);

public sealed record StockDocumentLineDetails(
    Guid ProductId,
    Guid WarehouseId,
    decimal Quantity,
    StockMovementDirection Direction,
    decimal? UnitCost);
