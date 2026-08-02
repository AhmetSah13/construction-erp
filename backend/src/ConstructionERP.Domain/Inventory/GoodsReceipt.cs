using ConstructionERP.Domain.Common;

namespace ConstructionERP.Domain.Inventory;

public sealed class GoodsReceipt
{
    public const int ReceiptNumberMaxLength = 40;
    public const int NoteMaxLength = 1000;
    public const int ExternalReferenceMaxLength = 100;
    public const int UnitPricePrecision = 18;
    public const int UnitPriceScale = 6;
    public const decimal MaximumUnitPrice = 999_999_999_999.999999m;
    public const string SupportedCurrency = "TRY";

    private readonly List<GoodsReceiptLine> _lines = [];

    private GoodsReceipt()
    {
        ReceiptNumber = string.Empty;
        Currency = SupportedCurrency;
    }

    private GoodsReceipt(
        Guid id,
        string receiptNumber,
        GoodsReceiptDetails details,
        DateTime utcNow)
    {
        if (id == Guid.Empty)
        {
            throw new DomainRuleViolationException("Goods receipt identifier is required.");
        }

        Id = id;
        ReceiptNumber = TextField.Required(
            receiptNumber, ReceiptNumberMaxLength, "Receipt number");
        Status = PurchasingDocumentStatus.Draft;
        CreatedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
        Currency = SupportedCurrency;

        Apply(details);
    }

    public Guid Id { get; private set; }
    public string ReceiptNumber { get; private set; }
    public Guid SupplierPartyId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public DateOnly ReceiptDate { get; private set; }
    public string Currency { get; private set; }
    public string? ExternalInvoiceNumber { get; private set; }
    public string? ExternalDispatchNumber { get; private set; }
    public string? ExternalOrderReference { get; private set; }
    public string? Note { get; private set; }
    public PurchasingDocumentStatus Status { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public DateTime? PostedAtUtc { get; private set; }
    public DateTime? ReversedAtUtc { get; private set; }
    public Guid? ExpenseId { get; private set; }
    public IReadOnlyCollection<GoodsReceiptLine> Lines => _lines;
    public decimal TotalAmount => _lines.Sum(line => line.LineTotal);

    public static GoodsReceipt CreateDraft(
        Guid id,
        string receiptNumber,
        GoodsReceiptDetails details,
        DateTime utcNow) =>
        new(id, receiptNumber, details, utcNow);

    public void Update(GoodsReceiptDetails details, DateTime utcNow)
    {
        EnsureDraft();
        Apply(details);
        UpdatedAtUtc = utcNow;
    }

    public void Post(Guid expenseId, DateTime utcNow)
    {
        EnsureDraft();
        if (expenseId == Guid.Empty)
        {
            throw new DomainRuleViolationException("Posted goods receipt expense is required.");
        }

        ExpenseId = expenseId;
        Status = PurchasingDocumentStatus.Posted;
        PostedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
    }

    public void MarkReversed(DateTime utcNow)
    {
        if (Status != PurchasingDocumentStatus.Posted)
        {
            throw new DomainRuleViolationException(
                "Only a posted goods receipt can be reversed.");
        }

        Status = PurchasingDocumentStatus.Reversed;
        ReversedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
    }

    public static string GenerateReceiptNumber(DateTime utcNow, Guid id)
    {
        var hex = id.ToString("N").ToUpperInvariant();
        return $"GRN-{utcNow:yyyyMMdd}-{hex[^12..]}";
    }

    private void Apply(GoodsReceiptDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);

        if (details.SupplierPartyId == Guid.Empty)
        {
            throw new DomainRuleViolationException("Supplier is required.");
        }

        if (details.WarehouseId == Guid.Empty)
        {
            throw new DomainRuleViolationException("Warehouse is required.");
        }

        if (!string.Equals(
                details.Currency?.Trim(),
                SupportedCurrency,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainRuleViolationException("Only TRY is supported for goods receipts.");
        }

        if (details.Lines.Count == 0)
        {
            throw new DomainRuleViolationException("At least one goods receipt line is required.");
        }

        SupplierPartyId = details.SupplierPartyId;
        WarehouseId = details.WarehouseId;
        ReceiptDate = details.ReceiptDate;
        Currency = SupportedCurrency;
        ExternalInvoiceNumber = TextField.Optional(
            details.ExternalInvoiceNumber, ExternalReferenceMaxLength, "External invoice number");
        ExternalDispatchNumber = TextField.Optional(
            details.ExternalDispatchNumber, ExternalReferenceMaxLength, "External dispatch number");
        ExternalOrderReference = TextField.Optional(
            details.ExternalOrderReference, ExternalReferenceMaxLength, "External order reference");
        Note = TextField.Optional(details.Note, NoteMaxLength, "Note");

        _lines.Clear();
        foreach (var line in details.Lines)
        {
            _lines.Add(GoodsReceiptLine.Create(
                Guid.CreateVersion7(), Id, line));
        }
    }

    private void EnsureDraft()
    {
        if (Status != PurchasingDocumentStatus.Draft)
        {
            throw new DomainRuleViolationException(
                "Only a draft goods receipt can be modified.");
        }
    }
}

public sealed class GoodsReceiptLine
{
    private GoodsReceiptLine()
    {
    }

    private GoodsReceiptLine(
        Guid id,
        Guid goodsReceiptId,
        Guid productId,
        Guid unitOfMeasureId,
        decimal quantity,
        decimal unitPrice)
    {
        Id = id;
        GoodsReceiptId = goodsReceiptId;
        ProductId = productId;
        UnitOfMeasureId = unitOfMeasureId;
        Quantity = quantity;
        UnitPrice = unitPrice;
    }

    public Guid Id { get; private set; }
    public Guid GoodsReceiptId { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid UnitOfMeasureId { get; private set; }
    public decimal Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal LineTotal => decimal.Round(
        Quantity * UnitPrice, 2, MidpointRounding.AwayFromZero);
    public PurchasingSourceIdentity SourceIdentity => new(
        PurchasingSourceDocumentType.GoodsReceipt, GoodsReceiptId, Id);

    public static GoodsReceiptLine Create(
        Guid id,
        Guid goodsReceiptId,
        GoodsReceiptLineDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);

        if (id == Guid.Empty || goodsReceiptId == Guid.Empty
            || details.ProductId == Guid.Empty || details.UnitOfMeasureId == Guid.Empty)
        {
            throw new DomainRuleViolationException(
                "Goods receipt line identifiers are required.");
        }

        StockMovement.ValidateQuantity(details.Quantity, StockMovement.QuantityScale);
        ValidateUnitPrice(details.UnitPrice);

        return new GoodsReceiptLine(
            id,
            goodsReceiptId,
            details.ProductId,
            details.UnitOfMeasureId,
            details.Quantity,
            details.UnitPrice);
    }

    public static void ValidateUnitPrice(decimal unitPrice)
    {
        if (unitPrice <= 0m || unitPrice > GoodsReceipt.MaximumUnitPrice)
        {
            throw new DomainRuleViolationException(
                $"Unit price must be greater than zero and no more than {GoodsReceipt.MaximumUnitPrice}.");
        }

        if (decimal.Round(unitPrice, GoodsReceipt.UnitPriceScale) != unitPrice)
        {
            throw new DomainRuleViolationException(
                $"Unit price must have at most {GoodsReceipt.UnitPriceScale} decimal places.");
        }
    }
}

public sealed record GoodsReceiptDetails(
    Guid SupplierPartyId,
    Guid WarehouseId,
    DateOnly ReceiptDate,
    string? Currency,
    string? ExternalInvoiceNumber,
    string? ExternalDispatchNumber,
    string? ExternalOrderReference,
    string? Note,
    IReadOnlyList<GoodsReceiptLineDetails> Lines);

public sealed record GoodsReceiptLineDetails(
    Guid ProductId,
    Guid UnitOfMeasureId,
    decimal Quantity,
    decimal UnitPrice);
