using ConstructionERP.Domain.Common;

namespace ConstructionERP.Domain.Inventory;

/// <summary>An immutable, posted quantity fact in the Inventory ledger.</summary>
public sealed class StockMovement
{
    public const int QuantityPrecision = 18;
    public const int QuantityScale = 6;
    public const decimal MaximumQuantity = 999_999_999_999.999999m;

    private StockMovement()
    {
    }

    private StockMovement(
        Guid id,
        Guid productId,
        Guid unitOfMeasureId,
        Guid warehouseId,
        decimal signedQuantity,
        StockMovementKind kind,
        StockMovementSourceType sourceType,
        Guid sourceDocumentId,
        Guid sourceLineId,
        StockMovementSourceLeg sourceLeg,
        DateOnly documentDate,
        DateTime postedAtUtc,
        Guid? reversalOfStockMovementId)
    {
        Id = id;
        ProductId = productId;
        UnitOfMeasureId = unitOfMeasureId;
        WarehouseId = warehouseId;
        SignedQuantity = signedQuantity;
        Kind = kind;
        SourceType = sourceType;
        SourceDocumentId = sourceDocumentId;
        SourceLineId = sourceLineId;
        SourceLeg = sourceLeg;
        DocumentDate = documentDate;
        PostedAtUtc = postedAtUtc;
        CreatedAtUtc = postedAtUtc;
        ReversalOfStockMovementId = reversalOfStockMovementId;
    }

    public Guid Id { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid UnitOfMeasureId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public decimal SignedQuantity { get; private set; }
    public StockMovementKind Kind { get; private set; }
    public StockMovementSourceType SourceType { get; private set; }
    public Guid SourceDocumentId { get; private set; }
    public Guid SourceLineId { get; private set; }
    public StockMovementSourceLeg SourceLeg { get; private set; }
    public DateOnly DocumentDate { get; private set; }
    public DateTime PostedAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? ReversalOfStockMovementId { get; private set; }

    public bool IsReversal => ReversalOfStockMovementId is not null;

    public static StockMovement Create(
        Guid id,
        Product product,
        UnitOfMeasure unitOfMeasure,
        Warehouse warehouse,
        decimal quantity,
        StockMovementDirection direction,
        StockMovementKind kind,
        StockMovementSourceType sourceType,
        Guid sourceDocumentId,
        Guid sourceLineId,
        StockMovementSourceLeg sourceLeg,
        DateOnly documentDate,
        DateTime postedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(unitOfMeasure);
        ArgumentNullException.ThrowIfNull(warehouse);

        if (kind == StockMovementKind.Reversal)
        {
            throw new DomainRuleViolationException(
                "A normal stock movement cannot use the reversal movement kind.");
        }

        ValidateMasters(product, unitOfMeasure, warehouse);
        ValidateIdentity(id, sourceDocumentId, sourceLineId);
        ValidateQuantity(quantity, unitOfMeasure.QuantityScale);
        EnsureUtc(postedAtUtc);

        var signedQuantity = direction == StockMovementDirection.In ? quantity : -quantity;

        return new StockMovement(
            id,
            product.Id,
            unitOfMeasure.Id,
            warehouse.Id,
            signedQuantity,
            kind,
            sourceType,
            sourceDocumentId,
            sourceLineId,
            sourceLeg,
            documentDate,
            postedAtUtc,
            reversalOfStockMovementId: null);
    }

    public static StockMovement CreateReversal(
        Guid id,
        StockMovement original,
        StockMovementSourceType sourceType,
        Guid sourceDocumentId,
        Guid sourceLineId,
        StockMovementSourceLeg sourceLeg,
        DateOnly documentDate,
        DateTime postedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(original);

        if (original.IsReversal || original.Kind == StockMovementKind.Reversal)
        {
            throw new DomainRuleViolationException("A reversal stock movement cannot be reversed.");
        }

        ValidateIdentity(id, sourceDocumentId, sourceLineId);
        EnsureUtc(postedAtUtc);

        return new StockMovement(
            id,
            original.ProductId,
            original.UnitOfMeasureId,
            original.WarehouseId,
            -original.SignedQuantity,
            StockMovementKind.Reversal,
            sourceType,
            sourceDocumentId,
            sourceLineId,
            sourceLeg,
            documentDate,
            postedAtUtc,
            original.Id);
    }

    public static void ValidateQuantity(decimal quantity, int allowedScale)
    {
        if (quantity <= 0m || quantity > MaximumQuantity)
        {
            throw new DomainRuleViolationException(
                $"Quantity must be greater than zero and no more than {MaximumQuantity}.");
        }

        if (decimal.Round(quantity, allowedScale, MidpointRounding.ToEven) != quantity)
        {
            throw new DomainRuleViolationException(
                $"Quantity exceeds the unit's allowed scale of {allowedScale}.");
        }
    }

    private static void ValidateMasters(
        Product product,
        UnitOfMeasure unitOfMeasure,
        Warehouse warehouse)
    {
        if (product.IsArchived)
        {
            throw new ArchivedRecordModificationException(
                "An archived product cannot receive a stock movement.");
        }

        if (unitOfMeasure.IsArchived)
        {
            throw new ArchivedRecordModificationException(
                "An archived unit of measure cannot receive a stock movement.");
        }

        if (warehouse.IsArchived)
        {
            throw new ArchivedRecordModificationException(
                "An archived warehouse cannot receive a stock movement.");
        }

        if (product.BaseUnitOfMeasureId != unitOfMeasure.Id)
        {
            throw new DomainRuleViolationException(
                "The stock movement unit must be the product's base unit of measure.");
        }
    }

    private static void ValidateIdentity(Guid id, Guid sourceDocumentId, Guid sourceLineId)
    {
        if (id == Guid.Empty || sourceDocumentId == Guid.Empty || sourceLineId == Guid.Empty)
        {
            throw new DomainRuleViolationException(
                "Movement, source document and source line identifiers are required.");
        }
    }

    private static void EnsureUtc(DateTime value)
    {
        if (value.Kind != DateTimeKind.Utc)
        {
            throw new DomainRuleViolationException("Stock movement timestamps must be UTC.");
        }
    }
}
