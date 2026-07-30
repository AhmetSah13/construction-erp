namespace ConstructionERP.Domain.Finance;

/// <summary>
/// Lifecycle of a supplier payment. Posted payments are corrected only by reversal.
/// </summary>
public enum PaymentStatus
{
    Draft = 1,
    Posted = 2,
    Reversed = 3,
}
