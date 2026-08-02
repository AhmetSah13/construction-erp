using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.UnitTests.Inventory;

public sealed class WarehouseTests
{
    private static readonly DateTime Now = new(2026, 8, 2, 9, 0, 0, DateTimeKind.Utc);

    private static WarehouseDetails ValidDetails() => new("WH-1", "Central Warehouse");

    [Fact]
    public void Create_StoresTheTrimmedValues()
    {
        var warehouse = Warehouse.Create(
            ValidDetails() with { Code = "  wh-1  ", Name = "  Central Warehouse  " },
            Now);

        Assert.Equal("wh-1", warehouse.Code);
        Assert.Equal("Central Warehouse", warehouse.Name);
        Assert.Equal(Now, warehouse.CreatedAtUtc);
        Assert.Equal(Now, warehouse.UpdatedAtUtc);
        Assert.False(warehouse.IsArchived);
    }

    [Fact]
    public void Create_DerivesTheNormalizedCode_SoThatUniquenessIgnoresCase()
    {
        var warehouse = Warehouse.Create(ValidDetails() with { Code = "wh-1" }, Now);

        Assert.Equal("WH-1", warehouse.NormalizedCode);
        Assert.Equal(warehouse.NormalizedCode, Warehouse.NormalizeCode("  Wh-1 "));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_RejectsAMissingCode(string? code)
    {
        var details = ValidDetails() with { Code = code };

        var exception = Assert.Throws<DomainRuleViolationException>(
            () => Warehouse.Create(details, Now));

        Assert.Contains("Code", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Create_RejectsACodeLongerThanTheColumn()
    {
        var details = ValidDetails() with { Code = new string('X', Warehouse.CodeMaxLength + 1) };

        Assert.Throws<DomainRuleViolationException>(() => Warehouse.Create(details, Now));
    }

    [Fact]
    public void Update_ReplacesTheValuesAndMovesUpdatedAtUtc()
    {
        var warehouse = Warehouse.Create(ValidDetails(), Now);
        var later = Now.AddHours(3);

        warehouse.Update(new WarehouseDetails("WH-2", "Site Warehouse"), later);

        Assert.Equal("WH-2", warehouse.Code);
        Assert.Equal("WH-2", warehouse.NormalizedCode);
        Assert.Equal("Site Warehouse", warehouse.Name);
        Assert.Equal(Now, warehouse.CreatedAtUtc);
        Assert.Equal(later, warehouse.UpdatedAtUtc);
    }

    [Fact]
    public void Archive_ClosesTheWarehouseWithoutDeletingIt()
    {
        var warehouse = Warehouse.Create(ValidDetails(), Now);
        var later = Now.AddDays(1);

        warehouse.Archive(later);

        Assert.True(warehouse.IsArchived);
        Assert.Equal(later, warehouse.UpdatedAtUtc);
    }

    [Fact]
    public void Update_IsRefusedOnceTheWarehouseIsArchived()
    {
        var warehouse = Warehouse.Create(ValidDetails(), Now);

        warehouse.Archive(Now);

        Assert.Throws<ArchivedRecordModificationException>(
            () => warehouse.Update(ValidDetails() with { Name = "Renamed" }, Now));

        Assert.Equal("Central Warehouse", warehouse.Name);
    }

    [Fact]
    public void Archive_IsRefusedOnceTheWarehouseIsArchived()
    {
        var warehouse = Warehouse.Create(ValidDetails(), Now);

        warehouse.Archive(Now);

        Assert.Throws<ArchivedRecordModificationException>(() => warehouse.Archive(Now.AddDays(1)));
    }

    [Fact]
    public void Restore_ReopensAnArchivedWarehouse()
    {
        var warehouse = Warehouse.Create(ValidDetails(), Now);
        var archivedAt = Now.AddDays(1);
        var restoredAt = Now.AddDays(2);

        warehouse.Archive(archivedAt);
        warehouse.Restore(restoredAt);

        Assert.False(warehouse.IsArchived);
        Assert.Equal(restoredAt, warehouse.UpdatedAtUtc);
    }

    [Fact]
    public void Restore_IsRefusedWhenTheWarehouseIsActive()
    {
        var warehouse = Warehouse.Create(ValidDetails(), Now);

        var exception = Assert.Throws<DomainRuleViolationException>(
            () => warehouse.Restore(Now.AddDays(1)));

        Assert.Contains("active warehouse", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(warehouse.IsArchived);
    }

    [Fact]
    public void DefaultCode_NormalizesToItself_SoTheMigrationSeedMatchesTheUniqueIndex()
    {
        Assert.Equal(Warehouse.DefaultCode, Warehouse.NormalizeCode(Warehouse.DefaultCode));
    }
}
