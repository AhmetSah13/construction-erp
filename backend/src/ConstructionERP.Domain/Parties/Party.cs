using ConstructionERP.Domain.Common;

namespace ConstructionERP.Domain.Parties;

/// <summary>
/// A person or organisation the company does business with: a customer, a supplier, a
/// subcontractor, or anything else that needs a current account.
/// </summary>
/// <remarks>
/// <para>
/// A party is one record no matter how many roles it holds, so that a single organisation
/// that both supplies material and performs work has one balance rather than two.
/// </para>
/// <para>
/// Deliberately absent: national identity numbers, dates of birth and any other sensitive
/// personal data. The tax number and tax office are commercial identifiers and are optional.
/// </para>
/// </remarks>
public sealed class Party
{
    public const int DisplayNameMaxLength = 200;
    public const int TaxNumberMaxLength = 20;
    public const int TaxOfficeMaxLength = 100;
    public const int EmailMaxLength = 254;
    public const int PhoneMaxLength = 50;
    public const int AddressMaxLength = 1000;

    private readonly List<PartyRoleAssignment> _roleAssignments = [];

    /// <summary>Materialisation constructor for Entity Framework Core only.</summary>
    private Party()
    {
        DisplayName = string.Empty;
    }

    private Party(
        Guid id,
        string displayName,
        PartyKind kind,
        IEnumerable<PartyRole> roles,
        PartyContactDetails contactDetails,
        DateTime utcNow)
    {
        Id = id;
        DisplayName = TextField.Required(displayName, DisplayNameMaxLength, "Display name");
        Kind = kind;
        CreatedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;

        ApplyRoles(roles);
        ApplyContactDetails(contactDetails);
    }

    public Guid Id { get; private set; }

    public string DisplayName { get; private set; }

    public PartyKind Kind { get; private set; }

    public string? TaxNumber { get; private set; }

    public string? TaxOffice { get; private set; }

    public string? Email { get; private set; }

    public string? Phone { get; private set; }

    public string? Address { get; private set; }

    public bool IsArchived { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    /// <summary>The party's roles as stored. Never empty.</summary>
    public IReadOnlyCollection<PartyRoleAssignment> RoleAssignments => _roleAssignments;

    /// <summary>The party's roles, in declaration order.</summary>
    public IReadOnlyCollection<PartyRole> Roles =>
        [.. _roleAssignments.Select(assignment => assignment.Role).Order()];

    public static Party Create(
        string displayName,
        PartyKind kind,
        IEnumerable<PartyRole> roles,
        PartyContactDetails contactDetails,
        DateTime utcNow) =>
        new(Guid.CreateVersion7(), displayName, kind, roles, contactDetails, utcNow);

    public bool HasRole(PartyRole role) =>
        _roleAssignments.Exists(assignment => assignment.Role == role);

    /// <summary>
    /// Whether this party may be referenced by another record being created or changed now.
    /// </summary>
    public bool IsAssignable => !IsArchived;

    public void Update(
        string displayName,
        PartyKind kind,
        IEnumerable<PartyRole> roles,
        PartyContactDetails contactDetails,
        DateTime utcNow)
    {
        EnsureNotArchived();

        DisplayName = TextField.Required(displayName, DisplayNameMaxLength, "Display name");
        Kind = kind;

        ApplyRoles(roles);
        ApplyContactDetails(contactDetails);

        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Closes the party to further use without deleting it. An archived party is restored
    /// only through the explicit <see cref="Restore"/> operation.
    /// </summary>
    public void Archive(DateTime utcNow)
    {
        EnsureNotArchived();

        IsArchived = true;
        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Reopens an archived party. Restoring an active party is refused.
    /// </summary>
    public void Restore(DateTime utcNow)
    {
        if (!IsArchived)
        {
            throw new DomainRuleViolationException(
                "An active party cannot be restored.");
        }

        IsArchived = false;
        UpdatedAtUtc = utcNow;
    }

    private void ApplyRoles(IEnumerable<PartyRole> roles)
    {
        ArgumentNullException.ThrowIfNull(roles);

        var requested = roles.ToList();

        if (requested.Count == 0)
        {
            throw new DomainRuleViolationException("A party must have at least one role.");
        }

        if (requested.Distinct().Count() != requested.Count)
        {
            throw new DomainRuleViolationException("A party cannot hold the same role twice.");
        }

        if (requested.Exists(role => !Enum.IsDefined(role)))
        {
            throw new DomainRuleViolationException("An unknown party role was supplied.");
        }

        // Existing assignments are kept so that Entity Framework Core sees an unchanged row
        // rather than a delete followed by an insert of the identical primary key.
        _roleAssignments.RemoveAll(assignment => !requested.Contains(assignment.Role));

        foreach (var role in requested.Where(role => !HasRole(role)))
        {
            _roleAssignments.Add(new PartyRoleAssignment(Id, role));
        }
    }

    private void ApplyContactDetails(PartyContactDetails contactDetails)
    {
        TaxNumber = TextField.Optional(contactDetails.TaxNumber, TaxNumberMaxLength, "Tax number");
        TaxOffice = TextField.Optional(contactDetails.TaxOffice, TaxOfficeMaxLength, "Tax office");
        Email = TextField.Optional(contactDetails.Email, EmailMaxLength, "Email");
        Phone = TextField.Optional(contactDetails.Phone, PhoneMaxLength, "Phone");
        Address = TextField.Optional(contactDetails.Address, AddressMaxLength, "Address");
    }

    private void EnsureNotArchived()
    {
        if (IsArchived)
        {
            throw new ArchivedRecordModificationException(
                "An archived party cannot be modified.");
        }
    }
}

/// <summary>
/// The optional commercial and contact fields of a <see cref="Party"/>, grouped so that they
/// do not turn every constructor and update into a six-argument positional call.
/// </summary>
public sealed record PartyContactDetails(
    string? TaxNumber = null,
    string? TaxOffice = null,
    string? Email = null,
    string? Phone = null,
    string? Address = null)
{
    public static PartyContactDetails None { get; } = new();
}
