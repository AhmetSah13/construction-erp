using Microsoft.AspNetCore.Identity;

namespace ConstructionERP.Infrastructure.Identity;

/// <summary>
/// The persisted account record for a person who can sign in.
/// </summary>
/// <remarks>
/// This is an ASP.NET Core Identity persistence type and therefore belongs to Infrastructure.
/// It is not a domain entity and must not be mirrored by one: the domain refers to a user by
/// <see cref="IdentityUser{TKey}.Id"/> only.
/// </remarks>
public sealed class ApplicationUser : IdentityUser<Guid>
{
    /// <summary>
    /// Human-readable name shown in the application shell and in audit records.
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;
}
