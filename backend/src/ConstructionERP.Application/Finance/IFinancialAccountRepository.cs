using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Finance;

namespace ConstructionERP.Application.Finance;

public interface IFinancialAccountRepository
{
    Task<PagedResult<FinancialAccountResponse>> SearchAsync(
        FinancialAccountSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<FinancialAccountResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<FinancialAccount?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    Task<bool> CodeExistsAsync(
        string code,
        Guid? excludedAccountId = null,
        CancellationToken cancellationToken = default);

    void Add(FinancialAccount account);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

public sealed record FinancialAccountSearchCriteria(
    string? Search,
    FinancialAccountType? Type,
    bool IncludeArchived,
    Pagination Pagination);
