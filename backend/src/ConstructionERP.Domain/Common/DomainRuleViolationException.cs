namespace ConstructionERP.Domain.Common;

/// <summary>
/// Thrown when an operation would leave a business entity in a state its invariants forbid.
/// </summary>
/// <remarks>
/// The domain is the last line of defence, not the first. Requests are validated in the
/// Application layer before they reach an entity, so an exception of this type reaching the
/// API means a code path bypassed validation. It is still mapped to a client error rather
/// than a 500, because the invariant it names is a business rule the caller can act on.
/// </remarks>
public class DomainRuleViolationException : Exception
{
    public DomainRuleViolationException()
        : base("A business rule was violated.")
    {
    }

    public DomainRuleViolationException(string message)
        : base(message)
    {
    }

    public DomainRuleViolationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Thrown when an archived record is modified.
/// </summary>
/// <remarks>
/// Archiving is the system's substitute for deletion (CLAUDE.md rule 16): the row stays,
/// but it is closed to further change until a future task introduces an explicit restore
/// operation.
/// </remarks>
public sealed class ArchivedRecordModificationException : DomainRuleViolationException
{
    public ArchivedRecordModificationException()
        : base("An archived record cannot be modified.")
    {
    }

    public ArchivedRecordModificationException(string message)
        : base(message)
    {
    }

    public ArchivedRecordModificationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
