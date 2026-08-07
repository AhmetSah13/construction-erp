using ConstructionERP.Domain.Common;

namespace ConstructionERP.Domain.Inventory;

/// <summary>
/// Warehouse material sold to an external customer (ADR-011 INV-07). List price plus an explicit
/// per-line override is entered by the operator; cost of goods sold is decided by the value ledger
/// at post time and frozen on each line, exactly like <see cref="ProjectMaterialIssue"/>.
/// </summary>
/// <remarks>
/// Every sale raises a <c>CustomerReceivable</c> for the full total; a cash or mixed sale
/// additionally posts an immediate <c>CustomerCollection</c> for <see cref="CashAmount"/> in the
/// same transaction. Both are created by the posting repository, never by this class, and their
/// identifiers are recorded here so a later reversal can find and undo them without inference.
/// </remarks>
public sealed class MaterialSale
{
    public const int SaleNumberMaxLength = 40;
    public const int NoteMaxLength = 1000;
    public const int ExternalReferenceMaxLength = 100;

    private readonly List<MaterialSaleLine> _lines = [];

    private MaterialSale()
    {
        SaleNumber = string.Empty;
    }

    private MaterialSale(
        Guid id,
        string saleNumber,
        MaterialSaleDetails details,
        DateTime utcNow)
    {
        if (id == Guid.Empty)
        {
            throw new DomainRuleViolationException("Material sale identifier is required.");
        }

        Id = id;
        SaleNumber = TextField.Required(saleNumber, SaleNumberMaxLength, "Sale number");
        Status = SalesDocumentStatus.Draft;
        CreatedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;

        Apply(details);
    }

    public Guid Id { get; private set; }
    public string SaleNumber { get; private set; }
    public Guid CustomerPartyId { get; private set; }
    public Guid? ProjectId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public DateOnly SaleDate { get; private set; }
    public string? ExternalReference { get; private set; }
    public string? Note { get; private set; }

    /// <summary>The amount collected immediately at posting time; zero means a fully credit sale.</summary>
    public decimal CashAmount { get; private set; }

    /// <summary>The account the cash portion is collected into. Required exactly when <see cref="CashAmount"/> is greater than zero.</summary>
    public Guid? FinancialAccountId { get; private set; }

    public SalesDocumentStatus Status { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public DateTime? PostedAtUtc { get; private set; }
    public DateTime? ReversedAtUtc { get; private set; }
    public IReadOnlyCollection<MaterialSaleLine> Lines => _lines;

    /// <summary>The receivable this sale raised once posted; null while still a draft.</summary>
    public Guid? CustomerReceivableId { get; private set; }

    /// <summary>
    /// The immediate collection this sale posted for <see cref="CashAmount"/>, when it was
    /// greater than zero. Null for a fully credit sale and while still a draft.
    /// </summary>
    public Guid? CustomerCollectionId { get; private set; }

    public decimal TotalAmount => _lines.Sum(line => line.LineTotal);

    public decimal CreditAmount => TotalAmount - CashAmount;

    /// <summary>The frozen cost of goods sold once posted; zero while still a draft.</summary>
    public decimal TotalCost => _lines.Sum(line => line.LineCost ?? 0m);

    public static MaterialSale CreateDraft(
        Guid id,
        string saleNumber,
        MaterialSaleDetails details,
        DateTime utcNow) =>
        new(id, saleNumber, details, utcNow);

    public void Update(MaterialSaleDetails details, DateTime utcNow)
    {
        EnsureDraft();
        Apply(details);
        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Freezes the sale with the cost of goods sold each line was allocated, and records the
    /// Finance documents the posting transaction raised alongside it.
    /// </summary>
    public void Post(
        IReadOnlyDictionary<Guid, (decimal UnitCost, decimal LineCost)> costByLineId,
        Guid customerReceivableId,
        Guid? customerCollectionId,
        DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(costByLineId);
        EnsureDraft();

        if (customerReceivableId == Guid.Empty)
        {
            throw new DomainRuleViolationException("A posted sale must record its receivable.");
        }

        foreach (var line in _lines)
        {
            if (!costByLineId.TryGetValue(line.Id, out var cost))
            {
                throw new DomainRuleViolationException(
                    "Every material sale line needs a frozen cost before posting.");
            }

            line.Freeze(cost.UnitCost, cost.LineCost);
        }

        CustomerReceivableId = customerReceivableId;
        CustomerCollectionId = customerCollectionId;
        Status = SalesDocumentStatus.Posted;
        PostedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
    }

    public void MarkReversed(DateTime utcNow)
    {
        if (Status != SalesDocumentStatus.Posted)
        {
            throw new DomainRuleViolationException("Only a posted material sale can be reversed.");
        }

        Status = SalesDocumentStatus.Reversed;
        ReversedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
    }

    public static string GenerateSaleNumber(DateTime utcNow, Guid id)
    {
        var hex = id.ToString("N").ToUpperInvariant();
        return $"SAL-{utcNow:yyyyMMdd}-{hex[^12..]}";
    }

    private void Apply(MaterialSaleDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);

        if (details.CustomerPartyId == Guid.Empty)
        {
            throw new DomainRuleViolationException("Customer is required.");
        }

        if (details.ProjectId == Guid.Empty)
        {
            throw new DomainRuleViolationException("Project, when provided, must be a valid identifier.");
        }

        if (details.WarehouseId == Guid.Empty)
        {
            throw new DomainRuleViolationException("Warehouse is required.");
        }

        if (details.Lines.Count == 0)
        {
            throw new DomainRuleViolationException("At least one sale line is required.");
        }

        if (details.CashAmount < 0m)
        {
            throw new DomainRuleViolationException("Cash amount cannot be negative.");
        }

        if (decimal.Round(details.CashAmount, 2) != details.CashAmount)
        {
            throw new DomainRuleViolationException("Cash amount must have at most two decimal places.");
        }

        if (details.CashAmount > 0m && details.FinancialAccountId is null)
        {
            throw new DomainRuleViolationException(
                "A financial account is required when the cash amount is greater than zero.");
        }

        if (details.CashAmount == 0m && details.FinancialAccountId is not null)
        {
            throw new DomainRuleViolationException(
                "A financial account cannot be set for a fully credit sale.");
        }

        CustomerPartyId = details.CustomerPartyId;
        ProjectId = details.ProjectId;
        WarehouseId = details.WarehouseId;
        CashAmount = details.CashAmount;
        FinancialAccountId = details.FinancialAccountId;
        SaleDate = details.SaleDate;
        ExternalReference = TextField.Optional(
            details.ExternalReference, ExternalReferenceMaxLength, "External reference");
        Note = TextField.Optional(details.Note, NoteMaxLength, "Note");

        _lines.Clear();
        foreach (var line in details.Lines)
        {
            _lines.Add(MaterialSaleLine.Create(Guid.CreateVersion7(), Id, line));
        }

        if (details.CashAmount > TotalAmount)
        {
            throw new DomainRuleViolationException(
                "Cash amount cannot exceed the sale total.");
        }
    }

    private void EnsureDraft()
    {
        if (Status != SalesDocumentStatus.Draft)
        {
            throw new DomainRuleViolationException("Only a draft material sale can be modified.");
        }
    }
}

public sealed class MaterialSaleLine
{
    private MaterialSaleLine()
    {
    }

    private MaterialSaleLine(
        Guid id,
        Guid materialSaleId,
        Guid productId,
        Guid unitOfMeasureId,
        decimal quantity,
        decimal unitPrice)
    {
        Id = id;
        MaterialSaleId = materialSaleId;
        ProductId = productId;
        UnitOfMeasureId = unitOfMeasureId;
        Quantity = quantity;
        UnitPrice = unitPrice;
    }

    public Guid Id { get; private set; }
    public Guid MaterialSaleId { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid UnitOfMeasureId { get; private set; }
    public decimal Quantity { get; private set; }

    /// <summary>The operator-entered price for this line: list price or an explicit override.</summary>
    public decimal UnitPrice { get; private set; }

    /// <summary>The moving average the pair carried at post time. Informational, six decimals.</summary>
    public decimal? UnitCost { get; private set; }

    /// <summary>
    /// The authoritative frozen cost of goods sold for this line, at two decimals. Null while
    /// Draft, immutable once Posted.
    /// </summary>
    public decimal? LineCost { get; private set; }

    public decimal LineTotal => decimal.Round(Quantity * UnitPrice, 2, MidpointRounding.AwayFromZero);

    internal void Freeze(decimal unitCost, decimal lineCost)
    {
        if (LineCost is not null)
        {
            throw new DomainRuleViolationException(
                "A material sale line cannot be frozen twice.");
        }

        if (unitCost <= 0m || lineCost <= 0m)
        {
            throw new DomainRuleViolationException(
                "A material sale line must freeze a positive cost.");
        }

        UnitCost = unitCost;
        LineCost = lineCost;
    }

    public static MaterialSaleLine Create(
        Guid id,
        Guid materialSaleId,
        MaterialSaleLineDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);

        if (id == Guid.Empty || materialSaleId == Guid.Empty
            || details.ProductId == Guid.Empty || details.UnitOfMeasureId == Guid.Empty)
        {
            throw new DomainRuleViolationException(
                "Material sale line identifiers are required.");
        }

        StockMovement.ValidateQuantity(details.Quantity, StockMovement.QuantityScale);
        GoodsReceiptLine.ValidateUnitPrice(details.UnitPrice);

        return new MaterialSaleLine(
            id, materialSaleId, details.ProductId, details.UnitOfMeasureId,
            details.Quantity, details.UnitPrice);
    }
}

public sealed record MaterialSaleDetails(
    Guid CustomerPartyId,
    Guid? ProjectId,
    Guid WarehouseId,
    DateOnly SaleDate,
    string? ExternalReference,
    string? Note,
    decimal CashAmount,
    Guid? FinancialAccountId,
    IReadOnlyList<MaterialSaleLineDetails> Lines);

public sealed record MaterialSaleLineDetails(
    Guid ProductId,
    Guid UnitOfMeasureId,
    decimal Quantity,
    decimal UnitPrice);
