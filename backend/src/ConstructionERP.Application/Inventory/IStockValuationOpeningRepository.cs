using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

public interface IStockValuationOpeningRepository
{
    Task<PagedResult<StockValuationOpeningResponse>> SearchAsync(
        StockValuationOpeningSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<StockValuationOpeningResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<StockValuationOpening?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<bool> DocumentNumberExistsAsync(
        string documentNumber,
        CancellationToken cancellationToken = default);

    /// <summary>The active Posted opening, or null while the system is still unvalued.</summary>
    Task<StockValuationStatusResponse> GetStatusAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The pairs a valuation opening would have to cover right now, for operator display.
    /// </summary>
    Task<IReadOnlyList<StockValuationCoverageResponse>> GetCoverageAsync(
        CancellationToken cancellationToken = default);

    void Add(StockValuationOpening opening);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);

    Task SaveUpdateAsync(
        StockValuationOpening opening,
        StockValuationOpeningDetails details,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Posts the cutover under the exclusive global valuation lock: coverage is checked, each
    /// line's valued quantity and value are frozen, and one opening cost entry per pair is
    /// appended, all in one transaction.
    /// </summary>
    Task SavePostAsync(
        StockValuationOpening opening,
        DateTime postedAtUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reverses the cutover, which is allowed only while no movement-linked cost entry depends on
    /// it. Appends the equal and opposite opening entries rather than deleting anything.
    /// </summary>
    Task SaveReversalAsync(
        StockValuationOpening opening,
        DateTime reversedAtUtc,
        CancellationToken cancellationToken = default);
}
