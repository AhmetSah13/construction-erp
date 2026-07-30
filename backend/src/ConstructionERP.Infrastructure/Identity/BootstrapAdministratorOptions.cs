namespace ConstructionERP.Infrastructure.Identity;

/// <summary>
/// The Development-only administrator account created at startup so that a fresh clone has a
/// way in. Values come from configuration, never from source.
/// </summary>
/// <remarks>
/// Supply them with <c>dotnet user-secrets</c> or the environment variables
/// <c>Identity__BootstrapAdministrator__Email</c> and
/// <c>Identity__BootstrapAdministrator__Password</c>. When either is missing the seeder logs a
/// warning and creates nothing. Non-Development environments never read these values.
/// </remarks>
public sealed class BootstrapAdministratorOptions
{
    /// <summary>The configuration section these options are bound from.</summary>
    public const string SectionName = "Identity:BootstrapAdministrator";

    /// <summary>Email address, which is also used as the sign-in user name.</summary>
    public string? Email { get; set; }

    /// <summary>Initial password. Must satisfy the configured password policy.</summary>
    public string? Password { get; set; }

    /// <summary>Optional display name; falls back to the email address.</summary>
    public string? DisplayName { get; set; }
}
