using ConstructionERP.Application.Parties;
using ConstructionERP.Domain.Parties;

namespace ConstructionERP.UnitTests.Parties;

public sealed class PartyWriteRequestValidatorTests
{
    private readonly PartyWriteRequestValidator _validator = new();

    private static PartyWriteRequest Valid() =>
        new("Anadolu Yapı", PartyKind.Organization, [PartyRole.Supplier]);

    [Fact]
    public void AcceptsAMinimalRequest()
    {
        Assert.True(_validator.Validate(Valid()).IsValid);
    }

    [Fact]
    public void RejectsAPartyWithoutARole()
    {
        var result = _validator.Validate(Valid() with { Roles = [] });

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, failure => failure.PropertyName == nameof(PartyWriteRequest.Roles));
    }

    [Fact]
    public void RejectsAMissingRolesCollection()
    {
        Assert.False(_validator.Validate(Valid() with { Roles = null }).IsValid);
    }

    [Fact]
    public void RejectsADuplicateRole()
    {
        var result = _validator.Validate(
            Valid() with { Roles = [PartyRole.Supplier, PartyRole.Supplier] });

        Assert.False(result.IsValid);
        Assert.Contains(
            result.Errors,
            failure => failure.ErrorMessage.Contains("twice", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void RejectsAMissingKind()
    {
        Assert.False(_validator.Validate(Valid() with { Kind = null }).IsValid);
    }

    [Fact]
    public void RejectsAMissingDisplayName()
    {
        Assert.False(_validator.Validate(Valid() with { DisplayName = "  " }).IsValid);
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("missing@domain")]
    public void RejectsAnUnusableEmailAddress(string email)
    {
        Assert.False(_validator.Validate(Valid() with { Email = email }).IsValid);
    }

    [Fact]
    public void AcceptsAnOmittedEmailAddress()
    {
        Assert.True(_validator.Validate(Valid() with { Email = null }).IsValid);
    }
}
