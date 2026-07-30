using Microsoft.Extensions.Logging;

namespace ConstructionERP.Infrastructure.Identity;

/// <summary>
/// Source-generated log messages for Identity startup, so that no message is formatted when
/// the level is disabled (CA1848).
/// </summary>
internal static partial class IdentityLog
{
    [LoggerMessage(
        EventId = 1000,
        Level = LogLevel.Information,
        Message = "Created role {RoleName}.")]
    public static partial void RoleCreated(ILogger logger, string roleName);

    [LoggerMessage(
        EventId = 1001,
        Level = LogLevel.Warning,
        Message = "No bootstrap administrator was created: configure {SectionName}:Email and " +
                  "{SectionName}:Password through user secrets or environment variables.")]
    public static partial void BootstrapAdministratorNotConfigured(ILogger logger, string sectionName);

    [LoggerMessage(
        EventId = 1002,
        Level = LogLevel.Information,
        Message = "Created bootstrap administrator {Email}.")]
    public static partial void BootstrapAdministratorCreated(ILogger logger, string email);

    [LoggerMessage(
        EventId = 1003,
        Level = LogLevel.Information,
        Message = "Applied pending Entity Framework Core migrations (Development).")]
    public static partial void MigrationsApplied(ILogger logger);
}
