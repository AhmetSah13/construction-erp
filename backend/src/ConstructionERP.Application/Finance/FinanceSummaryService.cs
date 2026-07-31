using ConstructionERP.Application.Common;

namespace ConstructionERP.Application.Finance;

/// <summary>Read models for supplier statements, project cost and account movement totals.</summary>
public sealed class FinanceSummaryService(IFinanceSummaryRepository summaries)
{
    public async Task<OperationResult<PartyStatementResponse>> GetPartyStatementAsync(
        Guid partyId,
        PartyStatementQuery query,
        CancellationToken cancellationToken = default)
    {
        var statement = await summaries.GetPartyStatementAsync(partyId, query, cancellationToken);

        return statement is null
            ? OperationResult.Failure<PartyStatementResponse>(
                OperationError.NotFound($"No party exists with identifier {partyId}."))
            : OperationResult.Success(statement);
    }

    public async Task<OperationResult<ProjectCostSummaryResponse>> GetProjectCostSummaryAsync(
        Guid projectId,
        ProjectCostSummaryQuery query,
        CancellationToken cancellationToken = default)
    {
        var summary = await summaries.GetProjectCostSummaryAsync(projectId, query, cancellationToken);

        return summary is null
            ? OperationResult.Failure<ProjectCostSummaryResponse>(
                OperationError.NotFound($"No project exists with identifier {projectId}."))
            : OperationResult.Success(summary);
    }

    public async Task<OperationResult<FinancialAccountSummaryResponse>> GetFinancialAccountSummaryAsync(
        Guid accountId,
        CancellationToken cancellationToken = default)
    {
        var summary = await summaries.GetFinancialAccountSummaryAsync(accountId, cancellationToken);

        return summary is null
            ? OperationResult.Failure<FinancialAccountSummaryResponse>(
                OperationError.NotFound($"No financial account exists with identifier {accountId}."))
            : OperationResult.Success(summary);
    }

    public async Task<OperationResult<FinancialAccountMovementListResponse>> GetFinancialAccountMovementsAsync(
        Guid accountId,
        FinancialAccountMovementListQuery query,
        CancellationToken cancellationToken = default)
    {
        var list = await summaries.GetFinancialAccountMovementsAsync(accountId, query, cancellationToken);

        return list is null
            ? OperationResult.Failure<FinancialAccountMovementListResponse>(
                OperationError.NotFound($"No financial account exists with identifier {accountId}."))
            : OperationResult.Success(list);
    }

    public async Task<OperationResult<ReceivableStatementResponse>> GetReceivableStatementAsync(
        Guid partyId, ReceivableStatementQuery query, CancellationToken cancellationToken = default)
    {
        var result = await summaries.GetReceivableStatementAsync(partyId, query, cancellationToken);
        return result is null ? OperationResult.Failure<ReceivableStatementResponse>(
            OperationError.NotFound($"No party exists with identifier {partyId}.")) : OperationResult.Success(result);
    }

    public async Task<OperationResult<ProjectRevenueSummaryResponse>> GetProjectRevenueSummaryAsync(
        Guid projectId, CancellationToken cancellationToken = default)
    {
        var result = await summaries.GetProjectRevenueSummaryAsync(projectId, cancellationToken);
        return result is null ? OperationResult.Failure<ProjectRevenueSummaryResponse>(
            OperationError.NotFound($"No project exists with identifier {projectId}.")) : OperationResult.Success(result);
    }
}
