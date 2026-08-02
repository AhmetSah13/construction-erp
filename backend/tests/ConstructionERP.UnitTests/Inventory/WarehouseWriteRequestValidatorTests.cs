using ConstructionERP.Application.Inventory;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.UnitTests.Inventory;

public sealed class WarehouseWriteRequestValidatorTests
{
    private readonly WarehouseWriteRequestValidator _validator = new();

    [Fact]
    public void AcceptsAMinimalRequest()
    {
        var result = _validator.Validate(new WarehouseWriteRequest("WH-1", "Central Warehouse"));

        Assert.True(result.IsValid);
    }

    [Fact]
    public void ReportsEveryMissingFieldInOneResponse()
    {
        var result = _validator.Validate(new WarehouseWriteRequest(null, "   "));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, failure => failure.PropertyName == nameof(WarehouseWriteRequest.Code));
        Assert.Contains(result.Errors, failure => failure.PropertyName == nameof(WarehouseWriteRequest.Name));
    }

    [Fact]
    public void RejectsACodeLongerThanTheColumn()
    {
        var result = _validator.Validate(
            new WarehouseWriteRequest(new string('X', Warehouse.CodeMaxLength + 1), "Central Warehouse"));

        Assert.False(result.IsValid);
    }
}
