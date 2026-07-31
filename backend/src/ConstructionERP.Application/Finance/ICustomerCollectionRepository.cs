using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Finance;

namespace ConstructionERP.Application.Finance;

public interface ICustomerCollectionRepository
{
    Task<PagedResult<CustomerCollectionResponse>> SearchAsync(CustomerCollectionSearchCriteria criteria, CancellationToken cancellationToken = default);
    Task<CustomerCollectionResponse?> FindResponseAsync(Guid id, CancellationToken cancellationToken = default);
    Task<CustomerCollection?> FindAsync(Guid id, CancellationToken cancellationToken = default);
    Task<bool> NumberExistsAsync(string number, CancellationToken cancellationToken = default);
    Task<decimal> SumPostedAsync(Guid receivableId, Guid? excludingCollectionId = null, CancellationToken cancellationToken = default);
    Task<ReceivableSettlementSummary?> GetSettlementSummaryAsync(Guid receivableId, CancellationToken cancellationToken = default);
    void Add(CustomerCollection collection);
    Task SavePostAsync(CustomerCollection collection, FinancialMovement movement,
        Guid receivableIdToLock, CancellationToken cancellationToken = default);
    Task SaveReversalAsync(CustomerCollection original, CustomerCollection reversal,
        FinancialMovement movement, Guid receivableIdToLock, CancellationToken cancellationToken = default);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

public sealed record CustomerCollectionSearchCriteria(string? Search, Guid? CustomerReceivableId,
    Guid? CustomerPartyId, Guid? FinancialAccountId, CollectionStatus? Status,
    DateOnly? FromDate, DateOnly? ToDate, Pagination Pagination);
