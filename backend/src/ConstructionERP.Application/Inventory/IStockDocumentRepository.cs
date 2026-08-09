using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.Application.Inventory;

public interface IStockDocumentRepository
{
    Task<PagedResult<StockDocumentResponse>> SearchAsync(
        StockDocumentSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<StockDocumentResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<StockDocument?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<bool> DocumentNumberExistsAsync(
        string documentNumber,
        CancellationToken cancellationToken = default);

    Task<bool> HasOpenDraftForProductAsync(
        Guid productId,
        CancellationToken cancellationToken = default);

    Task<bool> HasOpenDraftForWarehouseAsync(
        Guid warehouseId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<StockMovement>> GetMovementsForDocumentAsync(
        Guid documentId,
        CancellationToken cancellationToken = default);

    void Add(StockDocument document);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);

    Task SavePostAsync(
        StockDocument document,
        IReadOnlyCollection<StockMovement> movements,
        CancellationToken cancellationToken = default);

    Task SaveReversalAsync(
        StockDocument document,
        IReadOnlyCollection<StockMovement> reversalMovements,
        CancellationToken cancellationToken = default);
}
