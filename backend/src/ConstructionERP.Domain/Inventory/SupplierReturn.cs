using ConstructionERP.Domain.Common;

namespace ConstructionERP.Domain.Inventory;

public sealed class SupplierReturn
{
    public const int ReturnNumberMaxLength = 40;
    public const int NoteMaxLength = 1000;
    public const int ExternalReferenceMaxLength = 100;

    private readonly List<SupplierReturnLine> _lines = [];

    private SupplierReturn()
    {
        ReturnNumber = string.Empty;
        Currency = GoodsReceipt.SupportedCurrency;
    }

    private SupplierReturn(
        Guid id,
        string returnNumber,
        GoodsReceipt sourceReceipt,
        SupplierReturnDetails details,
        DateTime utcNow)
    {
        if (id == Guid.Empty)
        {
            throw new DomainRuleViolationException("Supplier return identifier is required.");
        }

        Id = id;
        ReturnNumber = TextField.Required(
            returnNumber, ReturnNumberMaxLength, "Return number");
        GoodsReceiptId = sourceReceipt.Id;
        SupplierPartyId = sourceReceipt.SupplierPartyId;
        WarehouseId = sourceReceipt.WarehouseId;
        Currency = sourceReceipt.Currency;
        Status = PurchasingDocumentStatus.Draft;
        CreatedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;

        Apply(sourceReceipt, details);
    }

    public Guid Id { get; private set; }
    public string ReturnNumber { get; private set; }
    public Guid GoodsReceiptId { get; private set; }
    public Guid SupplierPartyId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public DateOnly ReturnDate { get; private set; }
    public string Currency { get; private set; }
    public string? ExternalReference { get; private set; }
    public string? Note { get; private set; }
    public PurchasingDocumentStatus Status { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public DateTime? PostedAtUtc { get; private set; }
    public DateTime? ReversedAtUtc { get; private set; }
    public IReadOnlyCollection<SupplierReturnLine> Lines => _lines;

    /// <summary>
    /// The document's money: the credits actually allocated once posted, the indicative
    /// rounding while still a draft.
    /// </summary>
    public decimal TotalAmount => _lines.Sum(line => line.LineTotal);

    /// <summary>
    /// The payable credit this return posted. Reversal must restore exactly this amount rather
    /// than recomputing it from quantity and price.
    /// </summary>
    public decimal CreditedTotal => _lines.Sum(line => line.CreditedAmount ?? 0m);

    /// <summary>Whether every line carries the credit it was allocated at posting time.</summary>
    public bool IsFullyCredited => _lines.Count > 0 && _lines.All(line => line.CreditedAmount is not null);

    public static SupplierReturn CreateDraft(
        Guid id,
        string returnNumber,
        GoodsReceipt sourceReceipt,
        SupplierReturnDetails details,
        DateTime utcNow) =>
        new(id, returnNumber, sourceReceipt, details, utcNow);

    public void Update(
        GoodsReceipt sourceReceipt,
        SupplierReturnDetails details,
        DateTime utcNow)
    {
        EnsureDraft();
        EnsureSameSource(sourceReceipt);
        Apply(sourceReceipt, details);
        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Freezes the return with the payable credit each line was allocated.
    /// </summary>
    /// <param name="creditByLineId">
    /// The residual allocation decided under lock, keyed by return line. Every line must appear:
    /// a posted return without a recorded credit could not be reversed for the amount it raised.
    /// </param>
    public void Post(IReadOnlyDictionary<Guid, decimal> creditByLineId, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(creditByLineId);
        EnsureDraft();

        foreach (var line in _lines)
        {
            if (!creditByLineId.TryGetValue(line.Id, out var creditedAmount))
            {
                throw new DomainRuleViolationException(
                    "Every supplier return line needs a credit allocation before posting.");
            }

            line.AllocateCredit(creditedAmount);
        }

        Status = PurchasingDocumentStatus.Posted;
        PostedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
    }

    public void MarkReversed(DateTime utcNow)
    {
        if (Status != PurchasingDocumentStatus.Posted)
        {
            throw new DomainRuleViolationException(
                "Only a posted supplier return can be reversed.");
        }

        Status = PurchasingDocumentStatus.Reversed;
        ReversedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
    }

    public static string GenerateReturnNumber(DateTime utcNow, Guid id)
    {
        var hex = id.ToString("N").ToUpperInvariant();
        return $"SRT-{utcNow:yyyyMMdd}-{hex[^12..]}";
    }

    private void Apply(GoodsReceipt sourceReceipt, SupplierReturnDetails details)
    {
        ArgumentNullException.ThrowIfNull(sourceReceipt);
        ArgumentNullException.ThrowIfNull(details);

        if (sourceReceipt.Status != PurchasingDocumentStatus.Posted)
        {
            throw new DomainRuleViolationException(
                "A supplier return requires a posted goods receipt.");
        }

        if (details.Lines.Count == 0)
        {
            throw new DomainRuleViolationException(
                "At least one supplier return line is required.");
        }

        if (details.Lines.Select(line => line.GoodsReceiptLineId).Distinct().Count()
            != details.Lines.Count)
        {
            throw new DomainRuleViolationException(
                "A goods receipt line can appear only once in a supplier return.");
        }

        var sourceLines = sourceReceipt.Lines.ToDictionary(line => line.Id);

        ReturnDate = details.ReturnDate;
        ExternalReference = TextField.Optional(
            details.ExternalReference, ExternalReferenceMaxLength, "External reference");
        Note = TextField.Optional(details.Note, NoteMaxLength, "Note");

        _lines.Clear();
        foreach (var line in details.Lines)
        {
            if (!sourceLines.TryGetValue(line.GoodsReceiptLineId, out var sourceLine))
            {
                throw new DomainRuleViolationException(
                    "Every supplier return line must reference the source goods receipt.");
            }

            _lines.Add(SupplierReturnLine.Create(
                Guid.CreateVersion7(), Id, sourceLine, line.Quantity));
        }
    }

    private void EnsureSameSource(GoodsReceipt sourceReceipt)
    {
        ArgumentNullException.ThrowIfNull(sourceReceipt);
        if (sourceReceipt.Id != GoodsReceiptId)
        {
            throw new DomainRuleViolationException(
                "A supplier return cannot change its source goods receipt.");
        }
    }

    private void EnsureDraft()
    {
        if (Status != PurchasingDocumentStatus.Draft)
        {
            throw new DomainRuleViolationException(
                "Only a draft supplier return can be modified.");
        }
    }
}

public sealed class SupplierReturnLine
{
    private SupplierReturnLine()
    {
    }

    private SupplierReturnLine(
        Guid id,
        Guid supplierReturnId,
        GoodsReceiptLine sourceLine,
        decimal quantity)
    {
        Id = id;
        SupplierReturnId = supplierReturnId;
        GoodsReceiptLineId = sourceLine.Id;
        ProductId = sourceLine.ProductId;
        UnitOfMeasureId = sourceLine.UnitOfMeasureId;
        Quantity = quantity;
        UnitPrice = sourceLine.UnitPrice;
    }

    public Guid Id { get; private set; }
    public Guid SupplierReturnId { get; private set; }
    public Guid GoodsReceiptLineId { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid UnitOfMeasureId { get; private set; }
    public decimal Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }

    /// <summary>
    /// The payable credit this line actually received when its return posted, in TRY.
    /// </summary>
    /// <remarks>
    /// Persisted rather than derived. The amount depends on how much of the source receipt
    /// line's rounded total earlier posted returns already consumed, so it cannot be recomputed
    /// from this line's own quantity and price once other returns post or reverse. Null while
    /// the return is still a draft.
    /// </remarks>
    public decimal? CreditedAmount { get; private set; }

    /// <summary>
    /// What this line would credit on its own, before the residual allocation caps or completes
    /// it. Used for draft display and as the starting point of the allocation.
    /// </summary>
    public decimal IndicativeLineTotal => decimal.Round(
        Quantity * UnitPrice, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// The authoritative money for this line: what it was credited once posted, and the
    /// indicative rounding while it is still a draft.
    /// </summary>
    public decimal LineTotal => CreditedAmount ?? IndicativeLineTotal;

    public PurchasingSourceIdentity SourceIdentity => new(
        PurchasingSourceDocumentType.SupplierReturn, SupplierReturnId, Id);

    internal void AllocateCredit(decimal creditedAmount)
    {
        if (creditedAmount < 0m)
        {
            throw new DomainRuleViolationException(
                "A supplier return credit cannot be negative.");
        }

        if (decimal.Round(creditedAmount, 2) != creditedAmount)
        {
            throw new DomainRuleViolationException(
                "A supplier return credit must have at most two decimal places.");
        }

        CreditedAmount = creditedAmount;
    }

    public static SupplierReturnLine Create(
        Guid id,
        Guid supplierReturnId,
        GoodsReceiptLine sourceLine,
        decimal quantity)
    {
        ArgumentNullException.ThrowIfNull(sourceLine);

        if (id == Guid.Empty || supplierReturnId == Guid.Empty)
        {
            throw new DomainRuleViolationException(
                "Supplier return line identifiers are required.");
        }

        StockMovement.ValidateQuantity(quantity, StockMovement.QuantityScale);
        if (quantity > sourceLine.Quantity)
        {
            throw new DomainRuleViolationException(
                "A supplier return line cannot exceed its received quantity.");
        }

        return new SupplierReturnLine(id, supplierReturnId, sourceLine, quantity);
    }
}

public sealed record SupplierReturnDetails(
    DateOnly ReturnDate,
    string? ExternalReference,
    string? Note,
    IReadOnlyList<SupplierReturnLineDetails> Lines);

public sealed record SupplierReturnLineDetails(
    Guid GoodsReceiptLineId,
    decimal Quantity);
