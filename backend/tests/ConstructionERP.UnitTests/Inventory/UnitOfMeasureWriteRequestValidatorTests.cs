using ConstructionERP.Application.Inventory;

namespace ConstructionERP.UnitTests.Inventory;

public sealed class UnitOfMeasureWriteRequestValidatorTests
{
    private readonly UnitOfMeasureWriteRequestValidator _validator = new();

    [Fact]
    public void AcceptsAMinimalRequest()
    {
        var result = _validator.Validate(new UnitOfMeasureWriteRequest("KG", "Kilogram"));

        Assert.True(result.IsValid);
    }

    [Fact]
    public void ReportsEveryMissingFieldInOneResponse()
    {
        var result = _validator.Validate(new UnitOfMeasureWriteRequest(null, "   "));

        Assert.False(result.IsValid);
        Assert.Contains(
            result.Errors,
            failure => failure.PropertyName == nameof(UnitOfMeasureWriteRequest.Code));
        Assert.Contains(
            result.Errors,
            failure => failure.PropertyName == nameof(UnitOfMeasureWriteRequest.Name));
    }

    [Fact]
    public void RejectsACodeLongerThanTheColumn()
    {
        var result = _validator.Validate(
            new UnitOfMeasureWriteRequest(new string('X', ConstructionERP.Domain.Inventory.UnitOfMeasure.CodeMaxLength + 1), "Kilogram"));

        Assert.False(result.IsValid);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(7)]
    public void RejectsQuantityScaleOutsideTheApprovedRange(int quantityScale)
    {
        var result = _validator.Validate(new UnitOfMeasureWriteRequest("KG", "Kilogram", quantityScale));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.PropertyName == nameof(UnitOfMeasureWriteRequest.QuantityScale));
    }
}
