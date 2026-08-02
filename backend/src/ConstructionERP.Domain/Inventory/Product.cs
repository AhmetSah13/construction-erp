using ConstructionERP.Domain.Common;

namespace ConstructionERP.Domain.Inventory;

/// <summary>
/// A construction material or trade good the company purchases, stores, sells to customers, or
/// consumes in its own projects (ADR-011).
/// </summary>
/// <remarks>
/// <para>
/// Carries identity, its base unit and optional barcode only. Stock quantity is never stored
/// here: it is always derived from the append-only stock movement ledger, which is out of
/// scope for this version (CLAUDE.md "Financial Integrity": no independent mutable balance).
/// </para>
/// <para>
/// Lot, serial-number and expiry tracking, per-product unit conversions and pricing are
/// likewise later, explicitly separate extensions (ADR-011).
/// </para>
/// <para>
/// The base unit of measure is referenced by identifier, not by a navigation property: a
/// product and a unit of measure are separate aggregates and are loaded separately.
/// </para>
/// </remarks>
public sealed class Product
{
    public const int CodeMaxLength = 50;
    public const int NameMaxLength = 200;
    public const int BarcodeMaxLength = 64;

    /// <summary>Materialisation constructor for Entity Framework Core only.</summary>
    private Product()
    {
        Code = string.Empty;
        NormalizedCode = string.Empty;
        Name = string.Empty;
    }

    private Product(Guid id, ProductDetails details, DateTime utcNow)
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

    /// <summary>The human-facing product code, stored exactly as it was entered.</summary>
    public string Code { get; private set; }

    /// <summary>
    /// Upper-cased <see cref="Code"/>, so that uniqueness can be enforced case-insensitively by
    /// a plain unique index, the same technique <c>Project.NormalizedCode</c> uses.
    /// </summary>
    public string NormalizedCode { get; private set; }

    public string Name { get; private set; }

    /// <summary>The one unit this product is stocked, purchased and sold in.</summary>
    public Guid BaseUnitOfMeasureId { get; private set; }

    /// <summary>Optional identifier. Barcode support is optional, not mandatory (ADR-011).</summary>
    public string? Barcode { get; private set; }

    public bool IsArchived { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public static Product Create(ProductDetails details, DateTime utcNow) =>
        new(Guid.CreateVersion7(), details, utcNow);

    public void Update(ProductDetails details, DateTime utcNow)
    {
        EnsureNotArchived();

        Apply(details);

        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Closes the product to further use without deleting it. An archived product is restored
    /// only through the explicit <see cref="Restore"/> operation.
    /// </summary>
    public void Archive(DateTime utcNow)
    {
        EnsureNotArchived();

        IsArchived = true;
        UpdatedAtUtc = utcNow;
    }

    /// <summary>Reopens an archived product. Restoring an active product is refused.</summary>
    public void Restore(DateTime utcNow)
    {
        if (!IsArchived)
        {
            throw new DomainRuleViolationException("An active product cannot be restored.");
        }

        IsArchived = false;
        UpdatedAtUtc = utcNow;
    }

    /// <summary>Upper-cases a code the same way <see cref="NormalizedCode"/> is derived.</summary>
    public static string NormalizeCode(string? code) =>
        (code ?? string.Empty).Trim().ToUpperInvariant();

    private void Apply(ProductDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);

        if (details.BaseUnitOfMeasureId == Guid.Empty)
        {
            throw new DomainRuleViolationException("A base unit of measure is required.");
        }

        Code = TextField.Required(details.Code, CodeMaxLength, "Code");
        NormalizedCode = NormalizeCode(Code);
        Name = TextField.Required(details.Name, NameMaxLength, "Name");
        BaseUnitOfMeasureId = details.BaseUnitOfMeasureId;
        Barcode = TextField.Optional(details.Barcode, BarcodeMaxLength, "Barcode");
    }

    private void EnsureNotArchived()
    {
        if (IsArchived)
        {
            throw new ArchivedRecordModificationException("An archived product cannot be modified.");
        }
    }
}

/// <summary>
/// The full set of values that define a product, used by both creation and update so that the
/// two paths cannot drift apart.
/// </summary>
public sealed record ProductDetails(
    string? Code,
    string? Name,
    Guid BaseUnitOfMeasureId,
    string? Barcode = null);
