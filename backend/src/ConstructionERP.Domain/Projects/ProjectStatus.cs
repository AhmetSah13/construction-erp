namespace ConstructionERP.Domain.Projects;

/// <summary>
/// Where a construction project stands. This is a workflow state, not a financial one:
/// costs and revenue are recorded by the Finance module regardless of the status here.
/// </summary>
public enum ProjectStatus
{
    Draft = 1,
    Active = 2,
    OnHold = 3,
    Completed = 4,
    Cancelled = 5,
}
