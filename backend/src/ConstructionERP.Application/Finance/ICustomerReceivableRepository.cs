using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Finance;

namespace ConstructionERP.Application.Finance;

public interface ICustomerReceivableRepository
{
    Task<PagedResult<CustomerReceivableResponse>> SearchAsync(CustomerReceivableSearchCriteria criteria, CancellationToken cancellationToken = default);
    Task<CustomerReceivableResponse?> FindResponseAsync(Guid id, CancellationToken cancellationToken = default);
    Task<CustomerReceivable?> FindAsync(Guid id, CancellationToken cancellationToken = default);
    Task<bool> NumberExistsAsync(string number, CancellationToken cancellationToken = default);
    void Add(CustomerReceivable receivable);
    Task SavePostAsync(CustomerReceivable receivable, FinancialMovement movement, CancellationToken cancellationToken = default);
    Task SaveReversalAsync(CustomerReceivable original, CustomerReceivable reversal,
        FinancialMovement movement, CancellationToken cancellationToken = default);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

public sealed record CustomerReceivableSearchCriteria(string? Search, Guid? CustomerPartyId,
    Guid? ProjectId, ReceivableStatus? Status, DateOnly? FromDate, DateOnly? ToDate,
    DateOnly? DueFromDate, DateOnly? DueToDate, Pagination Pagination);
