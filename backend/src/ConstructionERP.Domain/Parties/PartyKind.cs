namespace ConstructionERP.Domain.Parties;

/// <summary>
/// Whether a party is a natural person or a legal entity.
/// </summary>
/// <remarks>
/// The kind is descriptive only. It does not change what a party may do; that is decided by
/// its <see cref="PartyRole"/> assignments.
/// </remarks>
public enum PartyKind
{
    Person = 1,
    Organization = 2,
}
