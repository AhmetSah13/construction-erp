using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.UnitTests.Inventory;

public sealed class UnitOfMeasureTests
{
    private static readonly DateTime Now = new(2026, 8, 2, 9, 0, 0, DateTimeKind.Utc);

    private static UnitOfMeasureDetails ValidDetails() => new("KG", "Kilogram", 3);

    [Fact]
    public void Create_StoresTheTrimmedValues()
    {
        var unitOfMeasure = UnitOfMeasure.Create(
            ValidDetails() with { Code = "  kg  ", Name = "  Kilogram  " },
            Now);

        Assert.Equal("kg", unitOfMeasure.Code);
        Assert.Equal("Kilogram", unitOfMeasure.Name);
        Assert.Equal(3, unitOfMeasure.QuantityScale);
        Assert.Equal(Now, unitOfMeasure.CreatedAtUtc);
        Assert.Equal(Now, unitOfMeasure.UpdatedAtUtc);
        Assert.False(unitOfMeasure.IsArchived);
    }

    [Fact]
    public void Create_DerivesTheNormalizedCode_SoThatUniquenessIgnoresCase()
    {
        var unitOfMeasure = UnitOfMeasure.Create(ValidDetails() with { Code = "kg" }, Now);

        Assert.Equal("KG", unitOfMeasure.NormalizedCode);
        Assert.Equal(unitOfMeasure.NormalizedCode, UnitOfMeasure.NormalizeCode("  Kg "));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_RejectsAMissingCode(string? code)
    {
        var details = ValidDetails() with { Code = code };

        var exception = Assert.Throws<DomainRuleViolationException>(
            () => UnitOfMeasure.Create(details, Now));

        Assert.Contains("Code", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Create_RejectsACodeLongerThanTheColumn()
    {
        var details = ValidDetails() with { Code = new string('X', UnitOfMeasure.CodeMaxLength + 1) };

        Assert.Throws<DomainRuleViolationException>(() => UnitOfMeasure.Create(details, Now));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_RejectsAMissingName(string? name)
    {
        var details = ValidDetails() with { Name = name };

        Assert.Throws<DomainRuleViolationException>(() => UnitOfMeasure.Create(details, Now));
    }

    [Fact]
    public void Update_ReplacesTheValuesAndMovesUpdatedAtUtc()
    {
        var unitOfMeasure = UnitOfMeasure.Create(ValidDetails(), Now);
        var later = Now.AddHours(3);

        unitOfMeasure.Update(new UnitOfMeasureDetails("AD", "Adet", 0), later);

        Assert.Equal("AD", unitOfMeasure.Code);
        Assert.Equal("AD", unitOfMeasure.NormalizedCode);
        Assert.Equal("Adet", unitOfMeasure.Name);
        Assert.Equal(0, unitOfMeasure.QuantityScale);
        Assert.Equal(Now, unitOfMeasure.CreatedAtUtc);
        Assert.Equal(later, unitOfMeasure.UpdatedAtUtc);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(7)]
    public void Create_RejectsQuantityScaleOutsideTheApprovedRange(int quantityScale)
    {
        Assert.Throws<DomainRuleViolationException>(() =>
            UnitOfMeasure.Create(ValidDetails() with { QuantityScale = quantityScale }, Now));
    }

    [Fact]
    public void Archive_ClosesTheUnitWithoutDeletingIt()
    {
        var unitOfMeasure = UnitOfMeasure.Create(ValidDetails(), Now);
        var later = Now.AddDays(1);

        unitOfMeasure.Archive(later);

        Assert.True(unitOfMeasure.IsArchived);
        Assert.Equal(later, unitOfMeasure.UpdatedAtUtc);
    }

    [Fact]
    public void Update_IsRefusedOnceTheUnitIsArchived()
    {
        var unitOfMeasure = UnitOfMeasure.Create(ValidDetails(), Now);

        unitOfMeasure.Archive(Now);

        Assert.Throws<ArchivedRecordModificationException>(
            () => unitOfMeasure.Update(ValidDetails() with { Name = "Renamed" }, Now));

        Assert.Equal("Kilogram", unitOfMeasure.Name);
    }

    [Fact]
    public void Archive_IsRefusedOnceTheUnitIsArchived()
    {
        var unitOfMeasure = UnitOfMeasure.Create(ValidDetails(), Now);

        unitOfMeasure.Archive(Now);

        Assert.Throws<ArchivedRecordModificationException>(() => unitOfMeasure.Archive(Now.AddDays(1)));
    }

    [Fact]
    public void Restore_ReopensAnArchivedUnit()
    {
        var unitOfMeasure = UnitOfMeasure.Create(ValidDetails(), Now);
        var archivedAt = Now.AddDays(1);
        var restoredAt = Now.AddDays(2);

        unitOfMeasure.Archive(archivedAt);
        unitOfMeasure.Restore(restoredAt);

        Assert.False(unitOfMeasure.IsArchived);
        Assert.Equal(restoredAt, unitOfMeasure.UpdatedAtUtc);
    }

    [Fact]
    public void Restore_IsRefusedWhenTheUnitIsActive()
    {
        var unitOfMeasure = UnitOfMeasure.Create(ValidDetails(), Now);

        var exception = Assert.Throws<DomainRuleViolationException>(
            () => unitOfMeasure.Restore(Now.AddDays(1)));

        Assert.Contains("active unit", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(unitOfMeasure.IsArchived);
    }
}
