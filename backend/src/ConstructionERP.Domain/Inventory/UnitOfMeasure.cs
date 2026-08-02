using ConstructionERP.Domain.Common;

namespace ConstructionERP.Domain.Inventory;

/// <summary>
/// The base unit a <see cref="Product"/> is stocked and moved in (e.g. "AD", "KG", "M").
/// </summary>
/// <remarks>
/// Per-product unit conversions (e.g. box-to-piece) are an explicit later extension
/// (ADR-011 assumption 7) and are not modelled here.
/// </remarks>
public sealed class UnitOfMeasure
{
    public const int CodeMaxLength = 20;
    public const int NameMaxLength = 100;
    public const int MinQuantityScale = 0;
    public const int MaxQuantityScale = 6;

    /// <summary>Materialisation constructor for Entity Framework Core only.</summary>
    private UnitOfMeasure()
    {
        Code = string.Empty;
        NormalizedCode = string.Empty;
        Name = string.Empty;
    }

    private UnitOfMeasure(Guid id, UnitOfMeasureDetails details, DateTime utcNow)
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

    /// <summary>The human-facing unit code, stored exactly as it was entered.</summary>
    public string Code { get; private set; }

    /// <summary>
    /// Upper-cased <see cref="Code"/>, so that uniqueness can be enforced case-insensitively by
    /// a plain unique index, the same technique <c>Project.NormalizedCode</c> uses.
    /// </summary>
    public string NormalizedCode { get; private set; }

    public string Name { get; private set; }

    /// <summary>The maximum fractional digits accepted for stock quantities in this unit.</summary>
    public int QuantityScale { get; private set; }

    public bool IsArchived { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public static UnitOfMeasure Create(UnitOfMeasureDetails details, DateTime utcNow) =>
        new(Guid.CreateVersion7(), details, utcNow);

    public void Update(UnitOfMeasureDetails details, DateTime utcNow)
    {
        EnsureNotArchived();

        Apply(details);

        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Closes the unit of measure to further use without deleting it. An archived unit is
    /// restored only through the explicit <see cref="Restore"/> operation.
    /// </summary>
    public void Archive(DateTime utcNow)
    {
        EnsureNotArchived();

        IsArchived = true;
        UpdatedAtUtc = utcNow;
    }

    /// <summary>Reopens an archived unit of measure. Restoring an active one is refused.</summary>
    public void Restore(DateTime utcNow)
    {
        if (!IsArchived)
        {
            throw new DomainRuleViolationException("An active unit of measure cannot be restored.");
        }

        IsArchived = false;
        UpdatedAtUtc = utcNow;
    }

    /// <summary>Upper-cases a code the same way <see cref="NormalizedCode"/> is derived.</summary>
    public static string NormalizeCode(string? code) =>
        (code ?? string.Empty).Trim().ToUpperInvariant();

    private void Apply(UnitOfMeasureDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);

        Code = TextField.Required(details.Code, CodeMaxLength, "Code");
        NormalizedCode = NormalizeCode(Code);
        Name = TextField.Required(details.Name, NameMaxLength, "Name");

        if (details.QuantityScale is < MinQuantityScale or > MaxQuantityScale)
        {
            throw new DomainRuleViolationException(
                $"Quantity scale must be between {MinQuantityScale} and {MaxQuantityScale}.");
        }

        QuantityScale = details.QuantityScale;
    }

    private void EnsureNotArchived()
    {
        if (IsArchived)
        {
            throw new ArchivedRecordModificationException("An archived unit of measure cannot be modified.");
        }
    }
}

/// <summary>
/// The full set of values that define a unit of measure, used by both creation and update so
/// that the two paths cannot drift apart.
/// </summary>
public sealed record UnitOfMeasureDetails(string? Code, string? Name, int QuantityScale = 6);
