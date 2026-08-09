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

    // ADR-011 INV-06 section 15. Only the codes INV-06A can raise are defined here; the project
    // issue and return codes arrive with the workflow that raises them.
    public const string ValuationNotActivated = "inventory.valuation_not_activated";
    public const string ValuationCoverageIncomplete = "inventory.valuation_coverage_incomplete";
    public const string ValuationCoverageInvalid = "inventory.valuation_coverage_invalid";
    public const string ValuationAlreadyActivated = "inventory.valuation_already_activated";
    public const string ValuationInUse = "inventory.valuation_in_use";
    public const string MissingUnitCost = "inventory.missing_unit_cost";
    public const string InsufficientCost = "inventory.insufficient_cost";

    // ADR-011 INV-06 section 15 (project material issue and return).
    public const string ArchivedProject = "inventory.archived_project";
    public const string OpenProjectIssue = "inventory.open_project_issue";
    public const string OpenProjectReturn = "inventory.open_project_return";
    public const string ActiveProjectReturn = "inventory.active_project_return";
    public const string SourceIssueNotPosted = "inventory.source_issue_not_posted";

    // ADR-011 INV-07 (material sales and customer returns).
    public const string ArchivedCustomer = "inventory.archived_customer";
    public const string OpenMaterialSale = "inventory.open_material_sale";
    public const string OpenCustomerReturn = "inventory.open_customer_return";
    public const string ActiveCustomerReturn = "inventory.active_customer_return";
    public const string ActiveCustomerCollection = "inventory.active_customer_collection";
    public const string SourceSaleNotPosted = "inventory.source_sale_not_posted";
    public const string InsufficientReceivable = "inventory.insufficient_receivable";
    public const string InvalidCashAmount = "inventory.invalid_cash_amount";

    // INV-08 (product and opening-stock import).
    public const string ImportInvalidFile = "inventory.import_invalid_file";
    public const string ImportRowErrors = "inventory.import_row_errors";
    public const string ImportConflict = "inventory.import_conflict";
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
