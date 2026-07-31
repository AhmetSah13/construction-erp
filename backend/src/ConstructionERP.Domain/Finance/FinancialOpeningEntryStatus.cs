namespace ConstructionERP.Domain.Finance;

/// <summary>Lifecycle of an opening entry: Draft → Posted → Reversed.</summary>
public enum FinancialOpeningEntryStatus
{
    /// <summary>Editable and without financial effect.</summary>
    Draft = 1,

    /// <summary>Immutable, and represented by exactly one authoritative movement.</summary>
    Posted = 2,

    /// <summary>Cancelled by an explicit counter-entry and an equal opposite movement.</summary>
    Reversed = 3,
}
