using ConstructionERP.Domain.Common;

namespace ConstructionERP.Domain.Projects;

/// <summary>
/// A construction project or site: the unit every cost, income and document is eventually
/// attributed to.
/// </summary>
/// <remarks>
/// <para>
/// This version carries identity and schedule only. Budget, contract value and any derived
/// financial figure belong to the Finance and Reporting modules, which must compute them
/// from authoritative movements rather than from a mutable field here (CLAUDE.md
/// "Financial Integrity").
/// </para>
/// <para>
/// The customer is referenced by identifier, not by a navigation property: a project and a
/// party are separate aggregates and are loaded separately.
/// </para>
/// </remarks>
public sealed class Project
{
    public const int CodeMaxLength = 50;
    public const int NameMaxLength = 200;
    public const int LocationMaxLength = 500;

    /// <summary>Materialisation constructor for Entity Framework Core only.</summary>
    private Project()
    {
        Code = string.Empty;
        NormalizedCode = string.Empty;
        Name = string.Empty;
    }

    private Project(Guid id, ProjectDetails details, DateTime utcNow)
    {
        Id = id;
        CreatedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;

        Code = string.Empty;
        NormalizedCode = string.Empty;
        Name = string.Empty;

        Apply(details);
    }

    public Guid Id { get; private set; }

    /// <summary>The human-facing project code, stored exactly as it was entered.</summary>
    public string Code { get; private set; }

    /// <summary>
    /// Upper-cased <see cref="Code"/>. It exists so that the uniqueness of a project code can
    /// be enforced case-insensitively by a plain unique index, which is the same technique
    /// ASP.NET Core Identity uses for user names and email addresses.
    /// </summary>
    public string NormalizedCode { get; private set; }

    public string Name { get; private set; }

    /// <summary>The customer this project is carried out for, when one is known.</summary>
    public Guid? CustomerPartyId { get; private set; }

    public string? Location { get; private set; }

    public DateOnly? StartDate { get; private set; }

    public DateOnly? ExpectedEndDate { get; private set; }

    public ProjectStatus Status { get; private set; }

    public bool IsArchived { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public static Project Create(ProjectDetails details, DateTime utcNow) =>
        new(Guid.CreateVersion7(), details, utcNow);

    public void Update(ProjectDetails details, DateTime utcNow)
    {
        EnsureNotArchived();

        Apply(details);

        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Closes the project to further use without deleting it. An archived project is restored
    /// only through the explicit <see cref="Restore"/> operation.
    /// </summary>
    public void Archive(DateTime utcNow)
    {
        EnsureNotArchived();

        IsArchived = true;
        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Reopens an archived project. Restoring an active project is refused.
    /// </summary>
    public void Restore(DateTime utcNow)
    {
        if (!IsArchived)
        {
            throw new DomainRuleViolationException(
                "An active project cannot be restored.");
        }

        IsArchived = false;
        UpdatedAtUtc = utcNow;
    }

    /// <summary>Upper-cases a code the same way <see cref="NormalizedCode"/> is derived.</summary>
    public static string NormalizeCode(string? code) =>
        (code ?? string.Empty).Trim().ToUpperInvariant();

    private void Apply(ProjectDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);

        if (details.ExpectedEndDate is { } end && details.StartDate is { } start && end < start)
        {
            throw new DomainRuleViolationException(
                "The expected end date cannot be earlier than the start date.");
        }

        if (!Enum.IsDefined(details.Status))
        {
            throw new DomainRuleViolationException("An unknown project status was supplied.");
        }

        Code = TextField.Required(details.Code, CodeMaxLength, "Code");
        NormalizedCode = NormalizeCode(Code);
        Name = TextField.Required(details.Name, NameMaxLength, "Name");
        Location = TextField.Optional(details.Location, LocationMaxLength, "Location");
        CustomerPartyId = details.CustomerPartyId;
        StartDate = details.StartDate;
        ExpectedEndDate = details.ExpectedEndDate;
        Status = details.Status;
    }

    private void EnsureNotArchived()
    {
        if (IsArchived)
        {
            throw new ArchivedRecordModificationException(
                "An archived project cannot be modified.");
        }
    }
}

/// <summary>
/// The full set of values that define a project, used by both creation and update so that
/// the two paths cannot drift apart.
/// </summary>
public sealed record ProjectDetails(
    string? Code,
    string? Name,
    ProjectStatus Status = ProjectStatus.Draft,
    Guid? CustomerPartyId = null,
    string? Location = null,
    DateOnly? StartDate = null,
    DateOnly? ExpectedEndDate = null);
