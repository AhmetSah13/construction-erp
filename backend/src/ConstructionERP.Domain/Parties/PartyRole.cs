namespace ConstructionERP.Domain.Parties;

/// <summary>
/// What a party is to the company. A party may hold several of these at once: the same
/// organisation is frequently both a supplier and a subcontractor.
/// </summary>
public enum PartyRole
{
    Customer = 1,
    Supplier = 2,
    Subcontractor = 3,
    Other = 4,
}
