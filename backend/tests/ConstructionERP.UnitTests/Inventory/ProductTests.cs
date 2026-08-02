using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.UnitTests.Inventory;

public sealed class ProductTests
{
    private static readonly DateTime Now = new(2026, 8, 2, 9, 0, 0, DateTimeKind.Utc);

    private static readonly Guid BaseUnitOfMeasureId = Guid.CreateVersion7();

    private static ProductDetails ValidDetails() => new("CEM-42", "Portland Cement", BaseUnitOfMeasureId);

    [Fact]
    public void Create_StoresTheTrimmedValues()
    {
        var product = Product.Create(
            ValidDetails() with { Code = "  cem-42  ", Name = "  Portland Cement  ", Barcode = "  1234  " },
            Now);

        Assert.Equal("cem-42", product.Code);
        Assert.Equal("Portland Cement", product.Name);
        Assert.Equal(BaseUnitOfMeasureId, product.BaseUnitOfMeasureId);
        Assert.Equal("1234", product.Barcode);
        Assert.Equal(Now, product.CreatedAtUtc);
        Assert.Equal(Now, product.UpdatedAtUtc);
        Assert.False(product.IsArchived);
    }

    [Fact]
    public void Create_DerivesTheNormalizedCode_SoThatUniquenessIgnoresCase()
    {
        var product = Product.Create(ValidDetails() with { Code = "cem-42" }, Now);

        Assert.Equal("CEM-42", product.NormalizedCode);
        Assert.Equal(product.NormalizedCode, Product.NormalizeCode("  Cem-42 "));
    }

    [Fact]
    public void Create_StoresAnOmittedBarcodeAsNull_RatherThanAsAnEmptyString()
    {
        var product = Product.Create(ValidDetails() with { Barcode = "   " }, Now);

        Assert.Null(product.Barcode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_RejectsAMissingCode(string? code)
    {
        var details = ValidDetails() with { Code = code };

        var exception = Assert.Throws<DomainRuleViolationException>(
            () => Product.Create(details, Now));

        Assert.Contains("Code", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Create_RejectsACodeLongerThanTheColumn()
    {
        var details = ValidDetails() with { Code = new string('X', Product.CodeMaxLength + 1) };

        Assert.Throws<DomainRuleViolationException>(() => Product.Create(details, Now));
    }

    [Fact]
    public void Create_RejectsAMissingBaseUnitOfMeasure()
    {
        var details = ValidDetails() with { BaseUnitOfMeasureId = Guid.Empty };

        var exception = Assert.Throws<DomainRuleViolationException>(
            () => Product.Create(details, Now));

        Assert.Contains("base unit", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Update_ReplacesTheValuesAndMovesUpdatedAtUtc()
    {
        var product = Product.Create(ValidDetails(), Now);
        var newUnit = Guid.CreateVersion7();
        var later = Now.AddHours(3);

        product.Update(new ProductDetails("CEM-43", "White Cement", newUnit, "5678"), later);

        Assert.Equal("CEM-43", product.Code);
        Assert.Equal("CEM-43", product.NormalizedCode);
        Assert.Equal("White Cement", product.Name);
        Assert.Equal(newUnit, product.BaseUnitOfMeasureId);
        Assert.Equal("5678", product.Barcode);
        Assert.Equal(Now, product.CreatedAtUtc);
        Assert.Equal(later, product.UpdatedAtUtc);
    }

    [Fact]
    public void Archive_ClosesTheProductWithoutDeletingIt()
    {
        var product = Product.Create(ValidDetails(), Now);
        var later = Now.AddDays(1);

        product.Archive(later);

        Assert.True(product.IsArchived);
        Assert.Equal(later, product.UpdatedAtUtc);
    }

    [Fact]
    public void Update_IsRefusedOnceTheProductIsArchived()
    {
        var product = Product.Create(ValidDetails(), Now);

        product.Archive(Now);

        Assert.Throws<ArchivedRecordModificationException>(
            () => product.Update(ValidDetails() with { Name = "Renamed" }, Now));

        Assert.Equal("Portland Cement", product.Name);
    }

    [Fact]
    public void Archive_IsRefusedOnceTheProductIsArchived()
    {
        var product = Product.Create(ValidDetails(), Now);

        product.Archive(Now);

        Assert.Throws<ArchivedRecordModificationException>(() => product.Archive(Now.AddDays(1)));
    }

    [Fact]
    public void Restore_ReopensAnArchivedProduct()
    {
        var product = Product.Create(ValidDetails(), Now);
        var archivedAt = Now.AddDays(1);
        var restoredAt = Now.AddDays(2);

        product.Archive(archivedAt);
        product.Restore(restoredAt);

        Assert.False(product.IsArchived);
        Assert.Equal(restoredAt, product.UpdatedAtUtc);
    }

    [Fact]
    public void Restore_IsRefusedWhenTheProductIsActive()
    {
        var product = Product.Create(ValidDetails(), Now);

        var exception = Assert.Throws<DomainRuleViolationException>(
            () => product.Restore(Now.AddDays(1)));

        Assert.Contains("active product", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(product.IsArchived);
    }
}
