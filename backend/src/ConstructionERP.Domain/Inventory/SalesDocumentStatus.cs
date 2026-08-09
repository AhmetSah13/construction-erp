namespace ConstructionERP.Domain.Inventory;

/// <summary>Lifecycle shared by <see cref="MaterialSale"/> and <see cref="CustomerReturn"/>.</summary>
public enum SalesDocumentStatus
{
    Draft,
    Posted,
    Reversed,
}
