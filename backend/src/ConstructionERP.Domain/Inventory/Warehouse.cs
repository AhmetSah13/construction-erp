using ConstructionERP.Domain.Common;

namespace ConstructionERP.Domain.Inventory;

/// <summary>
/// A physical or logical storage location material is received into, held in, and issued or
/// sold from.
/// </summary>
/// <remarks>
/// ADR-011 requires the architecture to support multiple warehouses while the initial setup
/// ships with a single default one ("Ana Depo"), seeded by the initial migration so the system
/// always has a valid warehouse to operate against. Stock quantity per warehouse is not stored
/// here: it belongs to the stock movement ledger (out of scope for this version).
/// </remarks>
public sealed class Warehouse
{
    public const int CodeMaxLength = 50;
    public const int NameMaxLength = 200;

    /// <summary>Code, name and identifier of the warehouse the initial migration seeds.</summary>
    public const string DefaultCode = "ANA-DEPO";
    public const string DefaultName = "Ana Depo";

    /// <summary>
    /// Fixed rather than randomly generated, so the seed is identical and idempotent across
    /// every environment the initial migration is applied to.
    /// </summary>
    public static readonly Guid DefaultId = Guid.Parse("00000000-0000-0000-0000-000000000001");

    /// <summary>Materialisation constructor for Entity Framework Core only.</summary>
    private Warehouse()
    {
        Code = string.Empty;
        NormalizedCode = string.Empty;
        Name = string.Empty;
    }

    private Warehouse(Guid id, WarehouseDetails details, DateTime utcNow)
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

    /// <summary>The human-facing warehouse code, stored exactly as it was entered.</summary>
    public string Code { get; private set; }

    /// <summary>
    /// Upper-cased <see cref="Code"/>, so that uniqueness can be enforced case-insensitively by
    /// a plain unique index, the same technique <c>Project.NormalizedCode</c> uses.
    /// </summary>
    public string NormalizedCode { get; private set; }

    public string Name { get; private set; }

    public bool IsArchived { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public static Warehouse Create(WarehouseDetails details, DateTime utcNow) =>
        new(Guid.CreateVersion7(), details, utcNow);

    public void Update(WarehouseDetails details, DateTime utcNow)
    {
        EnsureNotArchived();

        Apply(details);

        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Closes the warehouse to further use without deleting it. An archived warehouse is
    /// restored only through the explicit <see cref="Restore"/> operation.
    /// </summary>
    public void Archive(DateTime utcNow)
    {
        EnsureNotArchived();

        IsArchived = true;
        UpdatedAtUtc = utcNow;
    }

    /// <summary>Reopens an archived warehouse. Restoring an active one is refused.</summary>
    public void Restore(DateTime utcNow)
    {
        if (!IsArchived)
        {
            throw new DomainRuleViolationException("An active warehouse cannot be restored.");
        }

        IsArchived = false;
        UpdatedAtUtc = utcNow;
    }

    /// <summary>Upper-cases a code the same way <see cref="NormalizedCode"/> is derived.</summary>
    public static string NormalizeCode(string? code) =>
        (code ?? string.Empty).Trim().ToUpperInvariant();

    private void Apply(WarehouseDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);

        Code = TextField.Required(details.Code, CodeMaxLength, "Code");
        NormalizedCode = NormalizeCode(Code);
        Name = TextField.Required(details.Name, NameMaxLength, "Name");
    }

    private void EnsureNotArchived()
    {
        if (IsArchived)
        {
            throw new ArchivedRecordModificationException("An archived warehouse cannot be modified.");
        }
    }
}

/// <summary>
/// The full set of values that define a warehouse, used by both creation and update so that
/// the two paths cannot drift apart.
/// </summary>
public sealed record WarehouseDetails(string? Code, string? Name);
