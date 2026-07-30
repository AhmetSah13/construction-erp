using ConstructionERP.Application.Security;
using Microsoft.AspNetCore.Authorization;

namespace ConstructionERP.Api.Authorization;

/// <summary>
/// Registers one authorization policy per business permission.
/// </summary>
/// <remarks>
/// Endpoints name a permission, never a role. In this version every permission is satisfied
/// by the Administrator role, which is the only role the system provisions; when narrower
/// roles are introduced, the mapping changes here and no endpoint is touched.
/// <para>
/// Authorization is enforced by these policies on the server. What the React client shows or
/// hides is a convenience and is never the control (CLAUDE.md "Security").
/// </para>
/// </remarks>
public static class PermissionPolicies
{
    public static IServiceCollection AddPermissionPolicies(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        var builder = services.AddAuthorizationBuilder();

        foreach (var permission in Permissions.All)
        {
            builder.AddPolicy(permission, policy => policy
                .RequireAuthenticatedUser()
                .RequireRole(ApplicationRoles.Administrator));
        }

        return services;
    }
}
