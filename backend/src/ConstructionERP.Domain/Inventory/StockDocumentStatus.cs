namespace ConstructionERP.Domain.Inventory;

public enum StockDocumentStatus
{
    Draft,
    Posted,
    Reversed,
}

public enum StockDocumentType
{
    OpeningStock,
    Adjustment,
}

public enum StockAdjustmentReasonCode
{
    OpeningBalance,
    Damage,
    Loss,
    FoundStock,
    Correction,
    PhysicalCountCorrection,
    Other,
}
