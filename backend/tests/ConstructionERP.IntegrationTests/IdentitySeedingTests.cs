using ConstructionERP.Application.Security;
using ConstructionERP.Infrastructure.Identity;
using ConstructionERP.Infrastructure.Persistence;
using ConstructionERP.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConstructionERP.IntegrationTests;

[Collection(ApiCollectionDefinition.Name)]
public sealed class IdentitySeedingTests(PostgresDatabaseFixture database)
{
    [Fact]
    public async Task Startup_CreatesTheAdministratorRoleAndBootstrapUser()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var scope = factory.Services.CreateScope();

        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        Assert.True(await roleManager.RoleExistsAsync(ApplicationRoles.Administrator));

        var user = await userManager.FindByEmailAsync(PostgresDatabaseFixture.AdministratorEmail);

        Assert.NotNull(user);
        Assert.Equal(PostgresDatabaseFixture.AdministratorDisplayName, user.DisplayName);
        Assert.True(await userManager.IsInRoleAsync(user, ApplicationRoles.Administrator));
        Assert.True(await userManager.CheckPasswordAsync(user, PostgresDatabaseFixture.AdministratorPassword));
    }

    [Fact]
    public async Task Seeding_IsIdempotent_WhenRunRepeatedly()
    {
        using var factory = new ApiFactory(database.ConnectionString);

        // The hosted service has already seeded once while the host started. Running the seeder
        // twice more must leave exactly one role and one account behind.
        for (var run = 0; run < 2; run++)
        {
            using var scope = factory.Services.CreateScope();
            var seeder = scope.ServiceProvider.GetRequiredService<IdentitySeeder>();

            await seeder.EnsureRolesAsync(TestContext.Current.CancellationToken);

            Assert.True(await seeder.EnsureBootstrapAdministratorAsync(TestContext.Current.CancellationToken));
        }

        using var assertionScope = factory.Services.CreateScope();
        var dbContext = assertionScope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>();

        var administratorRoles = await dbContext.Roles
            .Where(role => role.Name == ApplicationRoles.Administrator)
            .CountAsync(TestContext.Current.CancellationToken);

        var bootstrapUsers = await dbContext.Users
            .Where(user => user.Email == PostgresDatabaseFixture.AdministratorEmail)
            .CountAsync(TestContext.Current.CancellationToken);

        var roleAssignments = await dbContext.UserRoles
            .CountAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, administratorRoles);
        Assert.Equal(1, bootstrapUsers);
        Assert.Equal(1, roleAssignments);
    }

    [Fact]
    public async Task Seeding_DoesNotResetAnExistingPassword()
    {
        using var factory = new ApiFactory(database.ConnectionString);

        string originalHash;

        using (var scope = factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByEmailAsync(PostgresDatabaseFixture.AdministratorEmail);

            originalHash = Assert.IsType<string>(user!.PasswordHash);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var seeder = scope.ServiceProvider.GetRequiredService<IdentitySeeder>();

            await seeder.EnsureBootstrapAdministratorAsync(TestContext.Current.CancellationToken);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByEmailAsync(PostgresDatabaseFixture.AdministratorEmail);

            Assert.Equal(originalHash, user!.PasswordHash);
        }
    }
}
