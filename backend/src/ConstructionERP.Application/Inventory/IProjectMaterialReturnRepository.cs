using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

/// <summary>
/// Persistence for project material returns and the stock, value and project-cost effects they
/// produce (ADR-011 INV-06 section 7).
/// </summary>
public interface IProjectMaterialReturnRepository
{
    Task<PagedResult<ProjectMaterialReturnResponse>> SearchAsync(
        ProjectMaterialReturnSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<ProjectMaterialReturnResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<ProjectMaterialReturn?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<bool> ReturnNumberExistsAsync(
        string returnNumber,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Cumulative quantity already returned against one issue line by posted returns. Advisory
    /// outside the posting transaction; the authoritative check runs under lock.
    /// </summary>
    Task<decimal> SumPostedQuantityForIssueLineAsync(
        Guid projectMaterialIssueLineId,
        Guid? excludingReturnId = null,
        CancellationToken cancellationToken = default);

    Task<bool> HasActivePostedReturnForIssueAsync(
        Guid projectMaterialIssueId,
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

    void Add(ProjectMaterialReturn projectReturn);

    Task SaveUpdateAsync(
        ProjectMaterialReturn projectReturn,
        ProjectMaterialIssue sourceIssue,
        ProjectMaterialReturnDetails details,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Commits, in one transaction: the inbound stock and value effects at the frozen issue-line
    /// cost with residual allocation, the project-cost credit Finance movement and the
    /// Draft -&gt; Posted lifecycle change.
    /// </summary>
    Task SavePostAsync(
        ProjectMaterialReturn projectReturn,
        DateTime postedAtUtc,
        CancellationToken cancellationToken = default);

    Task SaveReversalAsync(
        ProjectMaterialReturn projectReturn,
        DateTime reversedAtUtc,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
