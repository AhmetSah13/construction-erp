namespace ConstructionERP.Application.Security;

/// <summary>
/// The role names the system provisions and authorizes against.
/// </summary>
/// <remarks>
/// Roles are coarse identities. Business permissions are expressed as authorization policies
/// (CLAUDE.md "Security"); those policies are added by the modules that own the permission,
/// not here.
/// </remarks>
public static class ApplicationRoles
{
    /// <summary>Full access to every module. The only role the foundation provisions.</summary>
    public const string Administrator = "Administrator";

    /// <summary>Every role the startup seeder guarantees to exist.</summary>
    public static IReadOnlyList<string> All { get; } = [Administrator];
}
