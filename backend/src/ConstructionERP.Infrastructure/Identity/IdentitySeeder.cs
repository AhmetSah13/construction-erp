using ConstructionERP.Application.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ConstructionERP.Infrastructure.Identity;

/// <summary>
/// Brings the Identity tables to the state the application requires at startup.
/// </summary>
/// <remarks>
/// Every operation is idempotent: running it against an already-seeded database changes
/// nothing and reports success. It never resets an existing user's password.
/// </remarks>
public sealed class IdentitySeeder(
    RoleManager<ApplicationRole> roleManager,
    UserManager<ApplicationUser> userManager,
    IOptions<BootstrapAdministratorOptions> bootstrapAdministrator,
    ILogger<IdentitySeeder> logger)
{
    /// <summary>
    /// Creates any role in <see cref="ApplicationRoles.All"/> that does not exist yet.
    /// </summary>
    public async Task EnsureRolesAsync(CancellationToken cancellationToken = default)
    {
        foreach (var roleName in ApplicationRoles.All)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (await roleManager.RoleExistsAsync(roleName))
            {
                continue;
            }

            var result = await roleManager.CreateAsync(new ApplicationRole(roleName));

            if (!result.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Could not create role '{roleName}': {Describe(result)}");
            }

            IdentityLog.RoleCreated(logger, roleName);
        }
    }

    /// <summary>
    /// Ensures the Development bootstrap administrator exists and holds the Administrator role.
    /// </summary>
    /// <returns><c>true</c> when the account exists after the call; <c>false</c> when it was
    /// not configured.</returns>
    public async Task<bool> EnsureBootstrapAdministratorAsync(CancellationToken cancellationToken = default)
    {
        var options = bootstrapAdministrator.Value;

        if (string.IsNullOrWhiteSpace(options.Email) || string.IsNullOrWhiteSpace(options.Password))
        {
            IdentityLog.BootstrapAdministratorNotConfigured(
                logger,
                BootstrapAdministratorOptions.SectionName);

            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();

        var user = await userManager.FindByEmailAsync(options.Email);

        if (user is null)
        {
            user = new ApplicationUser
            {
                UserName = options.Email,
                Email = options.Email,
                // Development-only account: there is no email-sending flow to confirm through.
                EmailConfirmed = true,
                DisplayName = string.IsNullOrWhiteSpace(options.DisplayName)
                    ? options.Email
                    : options.DisplayName,
            };

            var createResult = await userManager.CreateAsync(user, options.Password);

            if (!createResult.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Could not create the bootstrap administrator: {Describe(createResult)}");
            }

            IdentityLog.BootstrapAdministratorCreated(logger, options.Email);
        }

        // The password of an existing account is deliberately left alone: re-running startup
        // must not silently reset a credential a developer has already changed.
        if (!await userManager.IsInRoleAsync(user, ApplicationRoles.Administrator))
        {
            var roleResult = await userManager.AddToRoleAsync(user, ApplicationRoles.Administrator);

            if (!roleResult.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Could not grant the Administrator role to the bootstrap administrator: {Describe(roleResult)}");
            }
        }

        return true;
    }

    private static string Describe(IdentityResult result) =>
        string.Join("; ", result.Errors.Select(error => $"{error.Code}: {error.Description}"));
}
