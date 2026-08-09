using ConstructionERP.Domain.Common;

namespace ConstructionERP.Domain.Inventory;

/// <summary>
/// Material a customer returns against a posted <see cref="MaterialSale"/> (ADR-011 INV-07).
/// Mirrors <see cref="SupplierReturn"/> -&gt; <see cref="GoodsReceiptLine"/> for the commercial
/// credit and <see cref="ProjectMaterialReturn"/> -&gt; <see cref="ProjectMaterialIssueLine"/> for
/// the stock re-entry, because a customer return is both at once: it credits what the customer was
/// charged, capped at the sale's outstanding receivable, and it returns stock at the cost that left
/// the warehouse when the sale posted.
/// </summary>
/// <remarks>
/// The return-refund decision gate settled this as credit-only: a return against a sale whose
/// receivable is already fully collected is refused rather than triggering a cash refund, exactly
/// as INV-05C settled the equivalent supplier-side question.
/// </remarks>
public sealed class CustomerReturn
{
    public const int ReturnNumberMaxLength = 40;
    public const int NoteMaxLength = 1000;

    private readonly List<CustomerReturnLine> _lines = [];

    private CustomerReturn()
    {
        ReturnNumber = string.Empty;
    }

    private CustomerReturn(
        Guid id,
        string returnNumber,
        MaterialSale sourceSale,
        CustomerReturnDetails details,
        DateTime utcNow)
    {
        if (id == Guid.Empty)
        {
            throw new DomainRuleViolationException("Customer return identifier is required.");
        }

        Id = id;
        ReturnNumber = TextField.Required(returnNumber, ReturnNumberMaxLength, "Return number");
        MaterialSaleId = sourceSale.Id;
        CustomerPartyId = sourceSale.CustomerPartyId;
        WarehouseId = sourceSale.WarehouseId;
        Status = SalesDocumentStatus.Draft;
        CreatedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;

        Apply(sourceSale, details);
    }

    public Guid Id { get; private set; }
    public string ReturnNumber { get; private set; }
    public Guid MaterialSaleId { get; private set; }
    public Guid CustomerPartyId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public DateOnly ReturnDate { get; private set; }
    public string? Note { get; private set; }
    public SalesDocumentStatus Status { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public DateTime? PostedAtUtc { get; private set; }
    public DateTime? ReversedAtUtc { get; private set; }
    public IReadOnlyCollection<CustomerReturnLine> Lines => _lines;

    /// <summary>The receivable credit this return actually raised once posted; zero while a draft.</summary>
    public decimal CreditedTotal => _lines.Sum(line => line.CreditedAmount ?? 0m);

    /// <summary>The stock cost this return actually recovered once posted; zero while a draft.</summary>
    public decimal CreditedCostTotal => _lines.Sum(line => line.CreditedCost ?? 0m);

    public bool IsFullyCredited =>
        _lines.Count > 0 && _lines.All(line => line.CreditedAmount is not null && line.CreditedCost is not null);

    public static CustomerReturn CreateDraft(
        Guid id,
        string returnNumber,
        MaterialSale sourceSale,
        CustomerReturnDetails details,
        DateTime utcNow) =>
        new(id, returnNumber, sourceSale, details, utcNow);

    public void Update(MaterialSale sourceSale, CustomerReturnDetails details, DateTime utcNow)
    {
        EnsureDraft();
        EnsureSameSource(sourceSale);
        Apply(sourceSale, details);
        UpdatedAtUtc = utcNow;
    }

    public void Post(
        IReadOnlyDictionary<Guid, decimal> receivableCreditByLineId,
        IReadOnlyDictionary<Guid, decimal> stockCostByLineId,
        DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(receivableCreditByLineId);
        ArgumentNullException.ThrowIfNull(stockCostByLineId);
        EnsureDraft();

        foreach (var line in _lines)
        {
            if (!receivableCreditByLineId.TryGetValue(line.Id, out var creditedAmount)
                || !stockCostByLineId.TryGetValue(line.Id, out var creditedCost))
            {
                throw new DomainRuleViolationException(
                    "Every customer return line needs a receivable credit and a stock cost before posting.");
            }

            line.Allocate(creditedAmount, creditedCost);
        }

        Status = SalesDocumentStatus.Posted;
        PostedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
    }

    public void MarkReversed(DateTime utcNow)
    {
        if (Status != SalesDocumentStatus.Posted)
        {
            throw new DomainRuleViolationException("Only a posted customer return can be reversed.");
        }

        Status = SalesDocumentStatus.Reversed;
        ReversedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
    }

    public static string GenerateReturnNumber(DateTime utcNow, Guid id)
    {
        var hex = id.ToString("N").ToUpperInvariant();
        return $"CRT-{utcNow:yyyyMMdd}-{hex[^12..]}";
    }

    private void Apply(MaterialSale sourceSale, CustomerReturnDetails details)
    {
        ArgumentNullException.ThrowIfNull(sourceSale);
        ArgumentNullException.ThrowIfNull(details);

        if (sourceSale.Status != SalesDocumentStatus.Posted)
        {
            throw new DomainRuleViolationException("A customer return requires a posted sale.");
        }

        if (details.Lines.Count == 0)
        {
            throw new DomainRuleViolationException("At least one customer return line is required.");
        }

        if (details.Lines.Select(line => line.MaterialSaleLineId).Distinct().Count() != details.Lines.Count)
        {
            throw new DomainRuleViolationException(
                "A sale line can appear only once in a customer return.");
        }

        var sourceLines = sourceSale.Lines.ToDictionary(line => line.Id);

        ReturnDate = details.ReturnDate;
        Note = TextField.Optional(details.Note, NoteMaxLength, "Note");

        _lines.Clear();
        foreach (var line in details.Lines)
        {
            if (!sourceLines.TryGetValue(line.MaterialSaleLineId, out var sourceLine))
            {
                throw new DomainRuleViolationException(
                    "Every customer return line must reference the source sale.");
            }

            _lines.Add(CustomerReturnLine.Create(Guid.CreateVersion7(), Id, sourceLine, line.Quantity));
        }
    }

    private void EnsureSameSource(MaterialSale sourceSale)
    {
        ArgumentNullException.ThrowIfNull(sourceSale);
        if (sourceSale.Id != MaterialSaleId)
        {
            throw new DomainRuleViolationException("A customer return cannot change its source sale.");
        }
    }

    private void EnsureDraft()
    {
        if (Status != SalesDocumentStatus.Draft)
        {
            throw new DomainRuleViolationException("Only a draft customer return can be modified.");
        }
    }
}

public sealed class CustomerReturnLine
{
    private CustomerReturnLine()
    {
    }

    private CustomerReturnLine(
        Guid id,
        Guid customerReturnId,
        MaterialSaleLine sourceLine,
        decimal quantity)
    {
        Id = id;
        CustomerReturnId = customerReturnId;
        MaterialSaleLineId = sourceLine.Id;
        ProductId = sourceLine.ProductId;
        UnitOfMeasureId = sourceLine.UnitOfMeasureId;
        Quantity = quantity;
        UnitPrice = sourceLine.UnitPrice;
        UnitCost = sourceLine.UnitCost!.Value;
    }

    public Guid Id { get; private set; }
    public Guid CustomerReturnId { get; private set; }
    public Guid MaterialSaleLineId { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid UnitOfMeasureId { get; private set; }
    public decimal Quantity { get; private set; }

    /// <summary>Inherited from the source sale line: the commercial price the customer was charged.</summary>
    public decimal UnitPrice { get; private set; }

    /// <summary>Inherited from the source sale line: the frozen cost of goods sold, six decimals.</summary>
    public decimal UnitCost { get; private set; }

    /// <summary>
    /// The receivable credit this line actually received when posted, in TRY. Persisted rather
    /// than derived — see <see cref="SupplierReturnLine.CreditedAmount"/> for why. Null while Draft.
    /// </summary>
    public decimal? CreditedAmount { get; private set; }

    /// <summary>
    /// The stock cost this line actually recovered when posted, in TRY — what re-enters the
    /// warehouse. Independent of <see cref="CreditedAmount"/>, exactly as ADR-011 INV-06 section
    /// 9.1 keeps a supplier return's payable credit independent of its stock cost entry.
    /// </summary>
    public decimal? CreditedCost { get; private set; }

    public decimal IndicativeLineTotal => decimal.Round(
        Quantity * UnitPrice, 2, MidpointRounding.AwayFromZero);

    public decimal IndicativeLineCost => decimal.Round(
        Quantity * UnitCost, 2, MidpointRounding.AwayFromZero);

    public decimal LineTotal => CreditedAmount ?? IndicativeLineTotal;

    internal void Allocate(decimal creditedAmount, decimal creditedCost)
    {
        if (creditedAmount < 0m || creditedCost < 0m)
        {
            throw new DomainRuleViolationException(
                "A customer return credit cannot be negative.");
        }

        if (decimal.Round(creditedAmount, 2) != creditedAmount
            || decimal.Round(creditedCost, 2) != creditedCost)
        {
            throw new DomainRuleViolationException(
                "A customer return credit must have at most two decimal places.");
        }

        CreditedAmount = creditedAmount;
        CreditedCost = creditedCost;
    }

    public static CustomerReturnLine Create(
        Guid id,
        Guid customerReturnId,
        MaterialSaleLine sourceLine,
        decimal quantity)
    {
        ArgumentNullException.ThrowIfNull(sourceLine);

        if (id == Guid.Empty || customerReturnId == Guid.Empty)
        {
            throw new DomainRuleViolationException("Customer return line identifiers are required.");
        }

        if (sourceLine.UnitCost is null || sourceLine.LineCost is null)
        {
            throw new DomainRuleViolationException(
                "A customer return can only reference a posted sale line.");
        }

        StockMovement.ValidateQuantity(quantity, StockMovement.QuantityScale);
        if (quantity > sourceLine.Quantity)
        {
            throw new DomainRuleViolationException(
                "A customer return line cannot exceed its sold quantity.");
        }

        return new CustomerReturnLine(id, customerReturnId, sourceLine, quantity);
    }
}

public sealed record CustomerReturnDetails(
    DateOnly ReturnDate,
    string? Note,
    IReadOnlyList<CustomerReturnLineDetails> Lines);

public sealed record CustomerReturnLineDetails(
    Guid MaterialSaleLineId,
    decimal Quantity);
