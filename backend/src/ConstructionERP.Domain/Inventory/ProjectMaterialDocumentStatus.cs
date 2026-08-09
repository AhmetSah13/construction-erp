namespace ConstructionERP.Domain.Inventory;

/// <summary>Lifecycle shared by <see cref="ProjectMaterialIssue"/> and <see cref="ProjectMaterialReturn"/>.</summary>
public enum ProjectMaterialDocumentStatus
{
    Draft,
    Posted,
    Reversed,
}
