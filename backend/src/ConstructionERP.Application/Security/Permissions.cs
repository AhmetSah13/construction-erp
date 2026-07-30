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

    public static class Finance
    {
        public static class Expenses
        {
            public const string Read = "Finance.Expenses.Read";
            public const string Create = "Finance.Expenses.Create";
            public const string Update = "Finance.Expenses.Update";
            public const string Post = "Finance.Expenses.Post";
            public const string Reverse = "Finance.Expenses.Reverse";
        }

        public static class Accounts
        {
            public const string Read = "Finance.Accounts.Read";
            public const string Create = "Finance.Accounts.Create";
            public const string Update = "Finance.Accounts.Update";
            public const string Archive = "Finance.Accounts.Archive";
        }

        public static class Payments
        {
            public const string Read = "Finance.Payments.Read";
            public const string Create = "Finance.Payments.Create";
            public const string Update = "Finance.Payments.Update";
            public const string Post = "Finance.Payments.Post";
            public const string Reverse = "Finance.Payments.Reverse";
        }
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
        Finance.Expenses.Read,
        Finance.Expenses.Create,
        Finance.Expenses.Update,
        Finance.Expenses.Post,
        Finance.Expenses.Reverse,
        Finance.Accounts.Read,
        Finance.Accounts.Create,
        Finance.Accounts.Update,
        Finance.Accounts.Archive,
        Finance.Payments.Read,
        Finance.Payments.Create,
        Finance.Payments.Update,
        Finance.Payments.Post,
        Finance.Payments.Reverse,
    ];
}
