using ConstructionERP.Domain.Parties;

namespace ConstructionERP.Application.Parties;

/// <summary>A party as returned by every party endpoint, in lists and singly.</summary>
public sealed record PartyResponse(
    Guid Id,
    string DisplayName,
    PartyKind Kind,
    IReadOnlyList<PartyRole> Roles,
    string? TaxNumber,
    string? TaxOffice,
    string? Email,
    string? Phone,
    string? Address,
    bool IsArchived,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

/// <summary>
/// The body of <c>POST /api/parties</c> and <c>PUT /api/parties/{id}</c>.
/// </summary>
/// <remarks>
/// One type for both: <c>PUT</c> replaces the record in full, so the two bodies carry the
/// same fields and must satisfy the same rules. Two identical types would only create a
/// second place for a rule to be forgotten.
/// <para>
/// Every field is nullable so that "absent" is distinguishable from "empty" and the
/// validator, rather than model binding, is what reports a missing value.
/// </para>
/// </remarks>
public sealed record PartyWriteRequest(
    string? DisplayName,
    PartyKind? Kind,
    IReadOnlyList<PartyRole>? Roles,
    string? TaxNumber = null,
    string? TaxOffice = null,
    string? Email = null,
    string? Phone = null,
    string? Address = null);

/// <summary>
/// The query string of <c>GET /api/parties</c>.
/// </summary>
/// <remarks>
/// Every value is nullable so that an omitted parameter is distinguishable from an explicit
/// zero, which minimal-API parameter binding would otherwise not preserve.
/// </remarks>
public sealed record PartyListQuery(
    string? Search = null,
    PartyRole? Role = null,
    PartyKind? Kind = null,
    bool? IncludeArchived = null,
    int? Page = null,
    int? PageSize = null);
