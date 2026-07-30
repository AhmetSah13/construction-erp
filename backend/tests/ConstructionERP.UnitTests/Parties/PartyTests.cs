using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Parties;

namespace ConstructionERP.UnitTests.Parties;

public sealed class PartyTests
{
    private static readonly DateTime Now = new(2026, 7, 30, 9, 0, 0, DateTimeKind.Utc);

    private static Party CreateSupplier() =>
        Party.Create(
            "Anadolu Yapı Malzemeleri",
            PartyKind.Organization,
            [PartyRole.Supplier],
            PartyContactDetails.None,
            Now);

    [Fact]
    public void Create_StoresTheTrimmedValuesAndTimestamps()
    {
        var party = Party.Create(
            "  Anadolu Yapı  ",
            PartyKind.Organization,
            [PartyRole.Supplier],
            new PartyContactDetails(TaxNumber: " 1234567890 ", Email: " info@anadolu.test "),
            Now);

        Assert.Equal("Anadolu Yapı", party.DisplayName);
        Assert.Equal("1234567890", party.TaxNumber);
        Assert.Equal("info@anadolu.test", party.Email);
        Assert.Equal(Now, party.CreatedAtUtc);
        Assert.Equal(Now, party.UpdatedAtUtc);
        Assert.False(party.IsArchived);
    }

    [Fact]
    public void Create_StoresBlankOptionalFieldsAsNull()
    {
        var party = Party.Create(
            "Mehmet Yılmaz",
            PartyKind.Person,
            [PartyRole.Other],
            new PartyContactDetails(TaxOffice: "   ", Phone: string.Empty),
            Now);

        Assert.Null(party.TaxOffice);
        Assert.Null(party.Phone);
    }

    [Fact]
    public void Create_KeepsSeveralRolesOnOneParty()
    {
        var party = Party.Create(
            "Öz Beton",
            PartyKind.Organization,
            [PartyRole.Supplier, PartyRole.Subcontractor],
            PartyContactDetails.None,
            Now);

        Assert.Equal([PartyRole.Supplier, PartyRole.Subcontractor], party.Roles);
        Assert.True(party.HasRole(PartyRole.Supplier));
        Assert.True(party.HasRole(PartyRole.Subcontractor));
        Assert.False(party.HasRole(PartyRole.Customer));
    }

    [Fact]
    public void Create_RejectsAPartyWithoutARole()
    {
        var exception = Assert.Throws<DomainRuleViolationException>(() => Party.Create(
            "Öz Beton",
            PartyKind.Organization,
            [],
            PartyContactDetails.None,
            Now));

        Assert.Contains("at least one role", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Create_RejectsADuplicateRole()
    {
        var exception = Assert.Throws<DomainRuleViolationException>(() => Party.Create(
            "Öz Beton",
            PartyKind.Organization,
            [PartyRole.Supplier, PartyRole.Supplier],
            PartyContactDetails.None,
            Now));

        Assert.Contains("same role twice", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_RejectsAMissingDisplayName(string? displayName)
    {
        Assert.Throws<DomainRuleViolationException>(() => Party.Create(
            displayName!,
            PartyKind.Organization,
            [PartyRole.Supplier],
            PartyContactDetails.None,
            Now));
    }

    [Fact]
    public void Create_RejectsADisplayNameLongerThanTheColumn()
    {
        Assert.Throws<DomainRuleViolationException>(() => Party.Create(
            new string('X', Party.DisplayNameMaxLength + 1),
            PartyKind.Organization,
            [PartyRole.Supplier],
            PartyContactDetails.None,
            Now));
    }

    [Fact]
    public void Update_AddsAndRemovesRolesWithoutTouchingTheOnesThatStay()
    {
        var party = CreateSupplier();
        var supplierAssignment = party.RoleAssignments.Single();

        party.Update(
            party.DisplayName,
            party.Kind,
            [PartyRole.Supplier, PartyRole.Customer],
            PartyContactDetails.None,
            Now.AddHours(1));

        Assert.Equal([PartyRole.Customer, PartyRole.Supplier], party.Roles);

        // The surviving assignment must be the same object, so that Entity Framework Core
        // sees an unchanged row instead of deleting and re-inserting the same primary key.
        Assert.Same(
            supplierAssignment,
            party.RoleAssignments.Single(assignment => assignment.Role == PartyRole.Supplier));
    }

    [Fact]
    public void Update_RejectsRemovingEveryRole()
    {
        var party = CreateSupplier();

        Assert.Throws<DomainRuleViolationException>(() => party.Update(
            party.DisplayName,
            party.Kind,
            [],
            PartyContactDetails.None,
            Now));

        Assert.Equal([PartyRole.Supplier], party.Roles);
    }

    [Fact]
    public void Archive_ClosesThePartyWithoutDeletingIt()
    {
        var party = CreateSupplier();
        var later = Now.AddDays(1);

        party.Archive(later);

        Assert.True(party.IsArchived);
        Assert.False(party.IsAssignable);
        Assert.Equal(later, party.UpdatedAtUtc);
    }

    [Fact]
    public void Update_IsRefusedOnceThePartyIsArchived()
    {
        var party = CreateSupplier();

        party.Archive(Now);

        Assert.Throws<ArchivedRecordModificationException>(() => party.Update(
            "Renamed",
            party.Kind,
            [PartyRole.Supplier],
            PartyContactDetails.None,
            Now));

        Assert.Equal("Anadolu Yapı Malzemeleri", party.DisplayName);
    }

    [Fact]
    public void Archive_IsRefusedOnceThePartyIsArchived()
    {
        var party = CreateSupplier();

        party.Archive(Now);

        Assert.Throws<ArchivedRecordModificationException>(() => party.Archive(Now.AddDays(1)));
    }

    [Fact]
    public void Restore_ReopensAnArchivedParty()
    {
        var party = CreateSupplier();
        var archivedAt = Now.AddDays(1);
        var restoredAt = Now.AddDays(2);

        party.Archive(archivedAt);
        party.Restore(restoredAt);

        Assert.False(party.IsArchived);
        Assert.True(party.IsAssignable);
        Assert.Equal(restoredAt, party.UpdatedAtUtc);
    }

    [Fact]
    public void Restore_IsRefusedWhenThePartyIsActive()
    {
        var party = CreateSupplier();

        var exception = Assert.Throws<DomainRuleViolationException>(
            () => party.Restore(Now.AddDays(1)));

        Assert.Contains("active party", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(party.IsArchived);
    }
}
