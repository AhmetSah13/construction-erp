namespace ConstructionERP.Application.Security;

/// <summary>
/// The named business permissions the API authorizes against. Each name is also the name of
/// an authorization policy registered by ConstructionERP.Api.
/// </summary>
/// <remarks>
/// Permissions are separate from <see cref="ApplicationRoles"/> on purpose. A role is who
/// someone is; a permission is what an endpoint requires. In this version the Administrator
/// role satisfies every permission, but endpoints already name the permission, so narrower
/// roles can be introduced later without touching a single endpoint.
/// </remarks>
public static class Permissions
{
    public static class Projects
    {
        public const string Read = "Projects.Read";
        public const string Create = "Projects.Create";
        public const string Update = "Projects.Update";
        public const string Archive = "Projects.Archive";
        public const string Restore = "Projects.Restore";
    }

    public static class Parties
    {
        public const string Read = "Parties.Read";
        public const string Create = "Parties.Create";
        public const string Update = "Parties.Update";
        public const string Archive = "Parties.Archive";
        public const string Restore = "Parties.Restore";
    }

    /// <summary>Every permission that must have a registered policy.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        Projects.Read,
        Projects.Create,
        Projects.Update,
        Projects.Archive,
        Projects.Restore,
        Parties.Read,
        Parties.Create,
        Parties.Update,
        Parties.Archive,
        Parties.Restore,
    ];
}
