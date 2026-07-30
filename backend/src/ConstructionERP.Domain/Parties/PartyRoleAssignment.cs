namespace ConstructionERP.Domain.Parties;

/// <summary>
/// One role held by one party.
/// </summary>
/// <remarks>
/// Roles are a separate relational row rather than a column of flags or a delimited string,
/// so that "every supplier" is an indexable join instead of a scan. The pair
/// (<see cref="PartyId"/>, <see cref="Role"/>) is the primary key, which is what makes a
/// duplicate role impossible in the database as well as in <see cref="Party"/>.
/// </remarks>
public sealed class PartyRoleAssignment
{
    private PartyRoleAssignment()
    {
    }

    internal PartyRoleAssignment(Guid partyId, PartyRole role)
    {
        PartyId = partyId;
        Role = role;
    }

    public Guid PartyId { get; private set; }

    public PartyRole Role { get; private set; }
}
