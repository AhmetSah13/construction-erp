using ConstructionERP.Application.Projects;
using ConstructionERP.Domain.Projects;

namespace ConstructionERP.UnitTests.Projects;

/// <summary>
/// The validator answers with every problem at once, which is what a form needs. These tests
/// pin the rules that the entity also enforces, so the two cannot drift apart silently.
/// </summary>
public sealed class ProjectWriteRequestValidatorTests
{
    private readonly ProjectWriteRequestValidator _validator = new();

    [Fact]
    public void AcceptsAMinimalRequest()
    {
        var result = _validator.Validate(new ProjectWriteRequest("SITE-1", "Riverside Tower"));

        Assert.True(result.IsValid);
    }

    [Fact]
    public void ReportsEveryMissingFieldInOneResponse()
    {
        var result = _validator.Validate(new ProjectWriteRequest(null, "   "));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, failure => failure.PropertyName == nameof(ProjectWriteRequest.Code));
        Assert.Contains(result.Errors, failure => failure.PropertyName == nameof(ProjectWriteRequest.Name));
    }

    [Fact]
    public void RejectsAnExpectedEndDateBeforeTheStartDate()
    {
        var result = _validator.Validate(new ProjectWriteRequest(
            "SITE-1",
            "Riverside Tower",
            StartDate: new DateOnly(2026, 3, 1),
            ExpectedEndDate: new DateOnly(2026, 2, 28)));

        Assert.False(result.IsValid);
        Assert.Contains(
            result.Errors,
            failure => failure.PropertyName == nameof(ProjectWriteRequest.ExpectedEndDate));
    }

    [Fact]
    public void RejectsAStatusThatIsNotADeclaredMember()
    {
        var result = _validator.Validate(new ProjectWriteRequest(
            "SITE-1",
            "Riverside Tower",
            Status: (ProjectStatus)99));

        Assert.False(result.IsValid);
    }

    [Fact]
    public void RejectsAnEmptyCustomerIdentifier()
    {
        var result = _validator.Validate(new ProjectWriteRequest(
            "SITE-1",
            "Riverside Tower",
            CustomerPartyId: Guid.Empty));

        Assert.False(result.IsValid);
    }
}
