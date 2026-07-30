using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Projects;

namespace ConstructionERP.UnitTests.Projects;

public sealed class ProjectTests
{
    private static readonly DateTime Now = new(2026, 7, 30, 9, 0, 0, DateTimeKind.Utc);

    private static ProjectDetails ValidDetails() => new("SITE-1", "Riverside Tower");

    [Fact]
    public void Create_StoresTheTrimmedValues()
    {
        var project = Project.Create(
            ValidDetails() with { Code = "  site-1  ", Name = "  Riverside Tower  ", Location = "  Ankara  " },
            Now);

        Assert.Equal("site-1", project.Code);
        Assert.Equal("Riverside Tower", project.Name);
        Assert.Equal("Ankara", project.Location);
        Assert.Equal(Now, project.CreatedAtUtc);
        Assert.Equal(Now, project.UpdatedAtUtc);
        Assert.False(project.IsArchived);
    }

    [Fact]
    public void Create_DerivesTheNormalizedCode_SoThatUniquenessIgnoresCase()
    {
        var project = Project.Create(ValidDetails() with { Code = "site-1" }, Now);

        Assert.Equal("SITE-1", project.NormalizedCode);
        Assert.Equal(project.NormalizedCode, Project.NormalizeCode("  SiTe-1 "));
    }

    [Fact]
    public void Create_DefaultsToDraft()
    {
        var project = Project.Create(ValidDetails(), Now);

        Assert.Equal(ProjectStatus.Draft, project.Status);
    }

    [Fact]
    public void Create_StoresAnOmittedLocationAsNull_RatherThanAsAnEmptyString()
    {
        var project = Project.Create(ValidDetails() with { Location = "   " }, Now);

        Assert.Null(project.Location);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_RejectsAMissingCode(string? code)
    {
        var details = ValidDetails() with { Code = code };

        var exception = Assert.Throws<DomainRuleViolationException>(
            () => Project.Create(details, Now));

        Assert.Contains("Code", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Create_RejectsACodeLongerThanTheColumn()
    {
        var details = ValidDetails() with { Code = new string('X', Project.CodeMaxLength + 1) };

        Assert.Throws<DomainRuleViolationException>(() => Project.Create(details, Now));
    }

    [Fact]
    public void Create_RejectsAnExpectedEndDateBeforeTheStartDate()
    {
        var details = ValidDetails() with
        {
            StartDate = new DateOnly(2026, 3, 1),
            ExpectedEndDate = new DateOnly(2026, 2, 28),
        };

        var exception = Assert.Throws<DomainRuleViolationException>(
            () => Project.Create(details, Now));

        Assert.Contains("expected end date", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Create_AcceptsAnExpectedEndDateOnTheStartDate()
    {
        var sameDay = new DateOnly(2026, 3, 1);

        var project = Project.Create(
            ValidDetails() with { StartDate = sameDay, ExpectedEndDate = sameDay },
            Now);

        Assert.Equal(sameDay, project.ExpectedEndDate);
    }

    [Fact]
    public void Create_AcceptsAnExpectedEndDateWithoutAStartDate()
    {
        var project = Project.Create(
            ValidDetails() with { ExpectedEndDate = new DateOnly(2026, 2, 28) },
            Now);

        Assert.Null(project.StartDate);
        Assert.Equal(new DateOnly(2026, 2, 28), project.ExpectedEndDate);
    }

    [Fact]
    public void Create_RejectsAStatusThatIsNotADeclaredMember()
    {
        var details = ValidDetails() with { Status = (ProjectStatus)99 };

        Assert.Throws<DomainRuleViolationException>(() => Project.Create(details, Now));
    }

    [Fact]
    public void Update_ReplacesTheValuesAndMovesUpdatedAtUtc()
    {
        var project = Project.Create(ValidDetails(), Now);
        var later = Now.AddHours(3);

        project.Update(
            new ProjectDetails("SITE-2", "Harbour Works", ProjectStatus.Active, null, "Izmir"),
            later);

        Assert.Equal("SITE-2", project.Code);
        Assert.Equal("SITE-2", project.NormalizedCode);
        Assert.Equal("Harbour Works", project.Name);
        Assert.Equal(ProjectStatus.Active, project.Status);
        Assert.Equal(Now, project.CreatedAtUtc);
        Assert.Equal(later, project.UpdatedAtUtc);
    }

    [Fact]
    public void Update_RejectsAnInvalidDateRange()
    {
        var project = Project.Create(ValidDetails(), Now);

        var details = ValidDetails() with
        {
            StartDate = new DateOnly(2026, 5, 1),
            ExpectedEndDate = new DateOnly(2026, 4, 1),
        };

        Assert.Throws<DomainRuleViolationException>(() => project.Update(details, Now));
    }

    [Fact]
    public void Archive_ClosesTheProjectWithoutDeletingIt()
    {
        var project = Project.Create(ValidDetails(), Now);
        var later = Now.AddDays(1);

        project.Archive(later);

        Assert.True(project.IsArchived);
        Assert.Equal(later, project.UpdatedAtUtc);
    }

    [Fact]
    public void Update_IsRefusedOnceTheProjectIsArchived()
    {
        var project = Project.Create(ValidDetails(), Now);

        project.Archive(Now);

        Assert.Throws<ArchivedRecordModificationException>(
            () => project.Update(ValidDetails() with { Name = "Renamed" }, Now));

        Assert.Equal("Riverside Tower", project.Name);
    }

    [Fact]
    public void Archive_IsRefusedOnceTheProjectIsArchived()
    {
        var project = Project.Create(ValidDetails(), Now);

        project.Archive(Now);

        Assert.Throws<ArchivedRecordModificationException>(() => project.Archive(Now.AddDays(1)));
    }

    [Fact]
    public void Restore_ReopensAnArchivedProject()
    {
        var project = Project.Create(ValidDetails(), Now);
        var archivedAt = Now.AddDays(1);
        var restoredAt = Now.AddDays(2);

        project.Archive(archivedAt);
        project.Restore(restoredAt);

        Assert.False(project.IsArchived);
        Assert.Equal(restoredAt, project.UpdatedAtUtc);
    }

    [Fact]
    public void Restore_IsRefusedWhenTheProjectIsActive()
    {
        var project = Project.Create(ValidDetails(), Now);

        var exception = Assert.Throws<DomainRuleViolationException>(
            () => project.Restore(Now.AddDays(1)));

        Assert.Contains("active project", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(project.IsArchived);
    }
}
