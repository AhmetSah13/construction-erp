using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.UnitTests.Inventory;

public sealed class ProjectMaterialDocumentTests
{
    private static readonly DateTime UtcNow = new(2026, 8, 7, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ProjectMaterialIssue_RequiresProjectWarehouseAndAtLeastOneLine()
    {
        var noProject = IssueDetails() with { ProjectId = Guid.Empty };
        var noWarehouse = IssueDetails() with { WarehouseId = Guid.Empty };
        var noLines = IssueDetails() with { Lines = [] };

        Assert.Throws<DomainRuleViolationException>(() => CreateIssue(noProject));
        Assert.Throws<DomainRuleViolationException>(() => CreateIssue(noWarehouse));
        Assert.Throws<DomainRuleViolationException>(() => CreateIssue(noLines));
    }

    [Fact]
    public void ProjectMaterialIssueLine_RejectsInvalidQuantity()
    {
        var invalidQuantity = IssueDetails() with
        {
            Lines = [IssueLine() with { Quantity = 1.0000001m }],
        };

        Assert.Throws<DomainRuleViolationException>(() => CreateIssue(invalidQuantity));
    }

    [Fact]
    public void ProjectMaterialIssueLine_HasNoCostUntilFrozenAtPost()
    {
        var issue = CreateIssue();
        var line = Assert.Single(issue.Lines);

        Assert.Null(line.UnitCost);
        Assert.Null(line.LineCost);
        Assert.Equal(0m, issue.TotalCost);
    }

    [Fact]
    public void ProjectMaterialIssueLine_Freeze_RequiresPositiveCostAndOnlyOnce()
    {
        var issue = CreateIssue();
        var line = Assert.Single(issue.Lines);

        Assert.Throws<DomainRuleViolationException>(() =>
            issue.Post(new Dictionary<Guid, (decimal, decimal)> { [line.Id] = (0m, 0m) }, UtcNow));
        Assert.Throws<DomainRuleViolationException>(() =>
            issue.Post(
                new Dictionary<Guid, (decimal, decimal)> { [line.Id] = (10m, -5m) }, UtcNow));

        PostIssue(issue, UtcNow.AddMinutes(1), 10m, 20m);

        Assert.Equal(10m, line.UnitCost);
        Assert.Equal(20m, line.LineCost);
        Assert.Equal(20m, issue.TotalCost);
    }

    [Fact]
    public void ProjectMaterialIssue_Post_RequiresEveryLineToHaveACostAllocation()
    {
        var issue = CreateIssue(IssueDetails() with
        {
            Lines = [IssueLine(), IssueLine()],
        });

        var firstLine = issue.Lines.First();

        Assert.Throws<DomainRuleViolationException>(() =>
            issue.Post(
                new Dictionary<Guid, (decimal, decimal)> { [firstLine.Id] = (5m, 10m) }, UtcNow));
    }

    [Fact]
    public void PostedProjectMaterialIssue_IsImmutableAndCanBeReversedOnce()
    {
        var issue = CreateIssue();
        PostIssue(issue, UtcNow.AddMinutes(1), 10m, 20m);

        Assert.Throws<DomainRuleViolationException>(() =>
            issue.Update(IssueDetails(), UtcNow.AddMinutes(2)));

        issue.MarkReversed(UtcNow.AddMinutes(2));

        Assert.Equal(ProjectMaterialDocumentStatus.Reversed, issue.Status);
        Assert.Throws<DomainRuleViolationException>(() =>
            issue.MarkReversed(UtcNow.AddMinutes(3)));
    }

    [Fact]
    public void ProjectMaterialReturn_RequiresPostedSourceIssue()
    {
        var issue = CreateIssue();
        var sourceLine = Assert.Single(issue.Lines);

        Assert.Throws<DomainRuleViolationException>(() =>
            CreateReturn(issue, ReturnDetails(sourceLine.Id)));
    }

    [Fact]
    public void ProjectMaterialReturn_InheritsIssueLineIdentityAndFrozenUnitCost()
    {
        var issue = PostedIssue(10m, 20m);
        var sourceLine = Assert.Single(issue.Lines);

        var projectReturn = CreateReturn(issue, ReturnDetails(sourceLine.Id, 1m));
        var line = Assert.Single(projectReturn.Lines);

        Assert.Equal(issue.ProjectId, projectReturn.ProjectId);
        Assert.Equal(issue.WarehouseId, projectReturn.WarehouseId);
        Assert.Equal(sourceLine.ProductId, line.ProductId);
        Assert.Equal(sourceLine.UnitOfMeasureId, line.UnitOfMeasureId);
        Assert.Equal(sourceLine.UnitCost, line.UnitCost);
        Assert.Equal(sourceLine.Id, line.ProjectMaterialIssueLineId);
    }

    [Fact]
    public void ProjectMaterialReturn_RejectsUnknownDuplicateOrExcessSourceLines()
    {
        var issue = PostedIssue(10m, 20m);
        var sourceLine = Assert.Single(issue.Lines);

        Assert.Throws<DomainRuleViolationException>(() =>
            CreateReturn(issue, ReturnDetails(Guid.CreateVersion7())));
        Assert.Throws<DomainRuleViolationException>(() =>
            CreateReturn(issue, ReturnDetails(sourceLine.Id, sourceLine.Quantity + 1m)));
        Assert.Throws<DomainRuleViolationException>(() =>
            CreateReturn(issue, ReturnDetails(sourceLine.Id) with
            {
                Lines =
                [
                    new ProjectMaterialReturnLineDetails(sourceLine.Id, 1m),
                    new ProjectMaterialReturnLineDetails(sourceLine.Id, 1m),
                ],
            }));
    }

    [Fact]
    public void ProjectMaterialReturn_FullReturn_RecoversExactlyTheFrozenLineCost()
    {
        var issue = PostedIssue(10m, 33m, quantity: 3m);
        var sourceLine = Assert.Single(issue.Lines);

        var projectReturn = CreateReturn(issue, ReturnDetails(sourceLine.Id, 3m));
        projectReturn.Post(
            new Dictionary<Guid, decimal> { [Assert.Single(projectReturn.Lines).Id] = 33m },
            UtcNow.AddMinutes(2));

        Assert.Equal(33m, projectReturn.CreditedTotal);
        Assert.True(projectReturn.IsFullyCredited);
    }

    [Fact]
    public void PostedProjectMaterialReturn_IsImmutableAndCanBeReversedOnce()
    {
        var issue = PostedIssue(10m, 20m);
        var projectReturn = CreateReturn(issue, ReturnDetails(Assert.Single(issue.Lines).Id));
        PostReturn(projectReturn, UtcNow.AddMinutes(2));

        Assert.Throws<DomainRuleViolationException>(() =>
            projectReturn.Update(
                issue, ReturnDetails(Assert.Single(issue.Lines).Id), UtcNow.AddMinutes(3)));

        projectReturn.MarkReversed(UtcNow.AddMinutes(3));

        Assert.Equal(ProjectMaterialDocumentStatus.Reversed, projectReturn.Status);
        Assert.Throws<DomainRuleViolationException>(() =>
            projectReturn.MarkReversed(UtcNow.AddMinutes(4)));
    }

    [Fact]
    public void ProjectMaterialReturn_RequiresAPositiveQuantityWithinTheLedgerScale()
    {
        var issue = PostedIssue(10m, 20m);
        var sourceLine = Assert.Single(issue.Lines);

        Assert.Throws<DomainRuleViolationException>(() =>
            CreateReturn(issue, ReturnDetails(sourceLine.Id, 0m)));
        Assert.Throws<DomainRuleViolationException>(() =>
            CreateReturn(issue, ReturnDetails(sourceLine.Id, -1m)));
        Assert.Throws<DomainRuleViolationException>(() =>
            CreateReturn(issue, ReturnDetails(sourceLine.Id, 1.0000001m)));
    }

    private static void PostIssue(
        ProjectMaterialIssue issue, DateTime utcNow, decimal unitCost, decimal lineCost) =>
        issue.Post(
            issue.Lines.ToDictionary(line => line.Id, _ => (unitCost, lineCost)), utcNow);

    private static void PostReturn(ProjectMaterialReturn projectReturn, DateTime utcNow) =>
        projectReturn.Post(
            projectReturn.Lines.ToDictionary(line => line.Id, line => line.IndicativeLineTotal),
            utcNow);

    private static ProjectMaterialIssue PostedIssue(
        decimal unitCost, decimal lineCost, decimal quantity = 1m)
    {
        var issue = CreateIssue(IssueDetails() with { Lines = [IssueLine() with { Quantity = quantity }] });
        PostIssue(issue, UtcNow.AddMinutes(1), unitCost, lineCost);
        return issue;
    }

    private static ProjectMaterialIssue CreateIssue(ProjectMaterialIssueDetails? details = null) =>
        ProjectMaterialIssue.CreateDraft(
            Guid.CreateVersion7(),
            "PMI-20260807-000000000001",
            details ?? IssueDetails(),
            UtcNow);

    private static ProjectMaterialReturn CreateReturn(
        ProjectMaterialIssue issue,
        ProjectMaterialReturnDetails details) =>
        ProjectMaterialReturn.CreateDraft(
            Guid.CreateVersion7(),
            "PMR-20260807-000000000001",
            issue,
            details,
            UtcNow.AddMinutes(1));

    private static ProjectMaterialIssueDetails IssueDetails() =>
        new(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            new DateOnly(2026, 8, 7),
            "Site consumption",
            [IssueLine()]);

    private static ProjectMaterialIssueLineDetails IssueLine() =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), 5m);

    private static ProjectMaterialReturnDetails ReturnDetails(
        Guid projectMaterialIssueLineId,
        decimal quantity = 1m) =>
        new(
            new DateOnly(2026, 8, 8),
            "Unused material",
            [new ProjectMaterialReturnLineDetails(projectMaterialIssueLineId, quantity)]);
}
