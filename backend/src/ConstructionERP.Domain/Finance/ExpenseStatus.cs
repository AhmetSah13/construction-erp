namespace ConstructionERP.Domain.Finance;

/// <summary>
/// Lifecycle of an expense. Posted records are corrected only by reversal, never by edit.
/// </summary>
public enum ExpenseStatus
{
    Draft = 1,
    Posted = 2,
    Reversed = 3,
}
