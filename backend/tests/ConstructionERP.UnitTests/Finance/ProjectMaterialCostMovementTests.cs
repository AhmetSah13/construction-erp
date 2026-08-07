using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Finance;

namespace ConstructionERP.UnitTests.Finance;

public sealed class ProjectMaterialCostMovementTests
{
    private static readonly DateOnly ValueDate = new(2026, 8, 7);
    private static readonly DateTime RecordedAtUtc =
        new(2026, 8, 7, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void IssueCost_IsAProjectCostPositionWithNoPartyAccountOrExpense()
    {
        var issueId = Guid.CreateVersion7();
        var projectId = Guid.CreateVersion7();

        var movement = FinancialMovement.ForProjectMaterialIssueCost(
            issueId, projectId, "PMI-20260807-000000000001", 150.25m, ValueDate, RecordedAtUtc);

        Assert.Equal(FinancialPositionType.ProjectCost, movement.PositionType);
        Assert.Equal(FinancialMovementKind.ProjectMaterialIssueCost, movement.Kind);
        Assert.Equal(150.25m, movement.SignedAmount);
        Assert.Null(movement.PartyId);
        Assert.Null(movement.FinancialAccountId);
        Assert.Null(movement.ExpenseId);
        Assert.Equal(projectId, movement.ProjectId);
        Assert.Equal(issueId, movement.ProjectMaterialIssueId);
    }

    [Fact]
    public void IssueCost_RequiresAPositiveAmount()
    {
        Assert.Throws<DomainRuleViolationException>(() =>
            FinancialMovement.ForProjectMaterialIssueCost(
                Guid.CreateVersion7(), Guid.CreateVersion7(), "PMI-1", 0m, ValueDate, RecordedAtUtc));
        Assert.Throws<DomainRuleViolationException>(() =>
            FinancialMovement.ForProjectMaterialIssueCost(
                Guid.CreateVersion7(), Guid.CreateVersion7(), "PMI-1", -10m, ValueDate, RecordedAtUtc));
    }

    [Fact]
    public void ReversedIssueCost_IsTheNegativeMirror()
    {
        var movement = FinancialMovement.ForReversedProjectMaterialIssueCost(
            Guid.CreateVersion7(), Guid.CreateVersion7(), "PMI-1", 40m, ValueDate, RecordedAtUtc);

        Assert.Equal(FinancialMovementKind.ProjectMaterialIssueCostReversal, movement.Kind);
        Assert.Equal(-40m, movement.SignedAmount);
    }

    [Fact]
    public void ReturnCredit_ReducesProjectCostAndReversalRestoresIt()
    {
        var returnId = Guid.CreateVersion7();
        var projectId = Guid.CreateVersion7();

        var credit = FinancialMovement.ForProjectMaterialReturnCredit(
            returnId, projectId, "PMR-1", 25m, ValueDate, RecordedAtUtc);
        var reversal = FinancialMovement.ForReversedProjectMaterialReturnCredit(
            returnId, projectId, "PMR-1", 25m, ValueDate, RecordedAtUtc);

        Assert.Equal(FinancialMovementKind.ProjectMaterialReturnCredit, credit.Kind);
        Assert.Equal(-25m, credit.SignedAmount);
        Assert.Equal(returnId, credit.ProjectMaterialReturnId);

        Assert.Equal(FinancialMovementKind.ProjectMaterialReturnCreditReversal, reversal.Kind);
        Assert.Equal(25m, reversal.SignedAmount);
    }
}
