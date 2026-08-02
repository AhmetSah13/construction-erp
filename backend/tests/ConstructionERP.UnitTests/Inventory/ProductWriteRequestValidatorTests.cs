using ConstructionERP.Application.Inventory;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.UnitTests.Inventory;

public sealed class ProductWriteRequestValidatorTests
{
    private readonly ProductWriteRequestValidator _validator = new();

    [Fact]
    public void AcceptsAMinimalRequest()
    {
        var result = _validator.Validate(
            new ProductWriteRequest("CEM-42", "Portland Cement", Guid.CreateVersion7()));

        Assert.True(result.IsValid);
    }

    [Fact]
    public void ReportsEveryMissingFieldInOneResponse()
    {
        var result = _validator.Validate(new ProductWriteRequest(null, "   ", null));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, failure => failure.PropertyName == nameof(ProductWriteRequest.Code));
        Assert.Contains(result.Errors, failure => failure.PropertyName == nameof(ProductWriteRequest.Name));
        Assert.Contains(
            result.Errors,
            failure => failure.PropertyName == nameof(ProductWriteRequest.BaseUnitOfMeasureId));
    }

    [Fact]
    public void RejectsAnEmptyBaseUnitOfMeasureIdentifier()
    {
        var result = _validator.Validate(
            new ProductWriteRequest("CEM-42", "Portland Cement", Guid.Empty));

        Assert.False(result.IsValid);
    }

    [Fact]
    public void RejectsACodeLongerThanTheColumn()
    {
        var result = _validator.Validate(new ProductWriteRequest(
            new string('X', Product.CodeMaxLength + 1),
            "Portland Cement",
            Guid.CreateVersion7()));

        Assert.False(result.IsValid);
    }

    [Fact]
    public void RejectsABarcodeLongerThanTheColumn()
    {
        var result = _validator.Validate(new ProductWriteRequest(
            "CEM-42",
            "Portland Cement",
            Guid.CreateVersion7(),
            new string('9', Product.BarcodeMaxLength + 1)));

        Assert.False(result.IsValid);
    }
}
