namespace ConstructionERP.Domain.Inventory;

public enum StockMovementKind
{
    OpeningStock,
    CountAdjustment,
    Purchase,
    SupplierReturn,
    ProjectIssue,
    ProjectReturn,
    Sale,
    CustomerReturn,
    Transfer,
    Reversal,
}

public enum StockMovementDirection
{
    In,
    Out,
}

public enum StockMovementSourceType
{
    OpeningStock,
    Adjustment,
    PurchaseReceipt,
    SupplierReturn,
    ProjectIssue,
    ProjectReturn,
    MaterialSale,
    CustomerReturn,
    WarehouseTransfer,
    StockCount,
}

public enum StockMovementSourceLeg
{
    Primary,
    TransferOut,
    TransferIn,
}
