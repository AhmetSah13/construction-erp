namespace ConstructionERP.Domain.Inventory;

public enum PurchasingDocumentStatus
{
    Draft,
    Posted,
    Reversed,
}

public enum PurchasingSourceDocumentType
{
    GoodsReceipt,
    SupplierReturn,
}

public readonly record struct PurchasingSourceIdentity(
    PurchasingSourceDocumentType DocumentType,
    Guid DocumentId,
    Guid LineId);
