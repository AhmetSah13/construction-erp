using Microsoft.AspNetCore.Identity;

namespace ConstructionERP.Infrastructure.Identity;

/// <summary>
/// The persisted role record. Role names come from
/// <see cref="Application.Security.ApplicationRoles"/>.
/// </summary>
public sealed class ApplicationRole : IdentityRole<Guid>
{
    public ApplicationRole()
    {
    }

    public ApplicationRole(string roleName)
        : base(roleName)
    {
    }
}
