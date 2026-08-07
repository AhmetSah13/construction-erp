using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

/// <summary>
/// Persistence for project material issues and the stock, value and project-cost effects they
/// produce (ADR-011 INV-06 section 6).
/// </summary>
public interface IProjectMaterialIssueRepository
{
    Task<PagedResult<ProjectMaterialIssueResponse>> SearchAsync(
        ProjectMaterialIssueSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<ProjectMaterialIssueResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<ProjectMaterialIssue?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<bool> IssueNumberExistsAsync(
        string issueNumber,
        CancellationToken cancellationToken = default);

    Task<bool> HasOpenDraftForProjectAsync(
        Guid projectId,
        CancellationToken cancellationToken = default);

    Task<bool> HasOpenDraftForProductAsync(
        Guid productId,
        CancellationToken cancellationToken = default);

    Task<bool> HasOpenDraftForUnitOfMeasureAsync(
        Guid unitOfMeasureId,
        CancellationToken cancellationToken = default);

    Task<bool> HasOpenDraftForWarehouseAsync(
        Guid warehouseId,
        CancellationToken cancellationToken = default);

    void Add(ProjectMaterialIssue issue);

    /// <summary>
    /// Replaces a draft issue's header and lines in one transaction, having first locked the
    /// issue row and re-decided its lifecycle under that lock.
    /// </summary>
    Task SaveUpdateAsync(
        ProjectMaterialIssue issue,
        ProjectMaterialIssueDetails details,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Commits, in one transaction: the valuation-gate check, the outbound stock and value
    /// effects (frozen per line under the ADR-011 residual rule), the project-cost Finance
    /// movement and the Draft -&gt; Posted lifecycle change.
    /// </summary>
    /// <exception cref="InventoryOperationException">
    /// The issue is no longer postable, valuation is not active, stock would go negative, or
    /// available value is insufficient for a required line cost.
    /// </exception>
    Task SavePostAsync(
        ProjectMaterialIssue issue,
        DateTime postedAtUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Restores stock, value and the project-cost effect atomically and marks the issue reversed.
    /// Refused while an active posted return still references this issue.
    /// </summary>
    Task SaveReversalAsync(
        ProjectMaterialIssue issue,
        DateTime reversedAtUtc,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
