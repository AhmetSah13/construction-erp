using ConstructionERP.Application.Common;

namespace ConstructionERP.Application.Finance;

/// <summary>
/// Read-only aggregations over <c>FinancialMovements</c>. Domain entities stay free of
/// reporting concerns; every figure is derived (no cached balance columns).
/// </summary>
public interface IFinanceSummaryRepository
{
    Task<PartyStatementResponse?> GetPartyStatementAsync(
        Guid partyId,
        PartyStatementQuery query,
        CancellationToken cancellationToken = default);

    Task<ProjectCostSummaryResponse?> GetProjectCostSummaryAsync(
        Guid projectId,
        ProjectCostSummaryQuery query,
        CancellationToken cancellationToken = default);

    Task<FinancialAccountSummaryResponse?> GetFinancialAccountSummaryAsync(
        Guid accountId,
        CancellationToken cancellationToken = default);

    Task<FinancialAccountMovementListResponse?> GetFinancialAccountMovementsAsync(
        Guid accountId,
        FinancialAccountMovementListQuery query,
        CancellationToken cancellationToken = default);

    Task<ReceivableStatementResponse?> GetReceivableStatementAsync(Guid partyId,
        ReceivableStatementQuery query, CancellationToken cancellationToken = default);

    Task<ProjectRevenueSummaryResponse?> GetProjectRevenueSummaryAsync(Guid projectId,
        CancellationToken cancellationToken = default);
}
