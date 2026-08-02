using ConstructionERP.Application.Common;

namespace ConstructionERP.Application.Inventory;

public static class InventoryErrorCodes
{
    public const string InsufficientStock = "inventory.insufficient_stock";
    public const string ArchivedProduct = "inventory.archived_product";
    public const string ArchivedWarehouse = "inventory.archived_warehouse";
    public const string ArchivedUnit = "inventory.archived_unit";
    public const string InvalidQuantity = "inventory.invalid_quantity";
    public const string InvalidQuantityPrecision = "inventory.invalid_quantity_precision";
    public const string DuplicateCode = "inventory.duplicate_code";
    public const string DuplicateSource = "inventory.duplicate_source";
    public const string InvalidLifecycle = "inventory.invalid_lifecycle";
    public const string ConcurrentConflict = "inventory.concurrent_conflict";
    public const string BaseUnitLocked = "inventory.base_unit_locked";
    public const string QuantityScaleLocked = "inventory.quantity_scale_locked";
    public const string UnitInUse = "inventory.unit_in_use";
    public const string NonZeroStock = "inventory.non_zero_stock";
    public const string LastActiveWarehouse = "inventory.last_active_warehouse";
    public const string OpenStockDocument = "inventory.open_stock_document";
    public const string ArchivedSupplier = "inventory.archived_supplier";
    public const string OpenGoodsReceipt = "inventory.open_goods_receipt";
    public const string ActiveSupplierReturn = "inventory.active_supplier_return";
    public const string ActiveSupplierPayment = "inventory.active_supplier_payment";
    public const string OpenSupplierReturn = "inventory.open_supplier_return";
    public const string SourceReceiptNotPosted = "inventory.source_receipt_not_posted";
    public const string ReturnQuantityExceeded = "inventory.return_quantity_exceeded";
    public const string InsufficientPayable = "inventory.insufficient_payable";
}

public sealed class InventoryOperationException(
    OperationErrorKind kind,
    string code,
    string message) : InvalidOperationException(message)
{
    public OperationErrorKind Kind { get; } = kind;
    public string Code { get; } = code;

    public OperationError ToOperationError() => Kind switch
    {
        OperationErrorKind.Conflict => OperationError.Conflict("İşlem gerçekleştirilemedi.", Message, Code),
        OperationErrorKind.Validation => new OperationError(
            OperationErrorKind.Validation,
            "Geçersiz stok işlemi.",
            Message,
            Code: Code),
        _ => new OperationError(Kind, "İşlem gerçekleştirilemedi.", Message, Code: Code),
    };
}
