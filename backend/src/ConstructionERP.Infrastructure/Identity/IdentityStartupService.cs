using ConstructionERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ConstructionERP.Infrastructure.Identity;

/// <summary>
/// Runs the Identity seeding once, when the host starts.
/// </summary>
/// <remarks>
/// <para>
/// In Development the schema is also brought up to date with <c>MigrateAsync</c> so that a
/// fresh clone works after <c>docker compose up</c> alone. Other environments must be migrated
/// by the deployment pipeline: startup here only reads and seeds, and fails loudly if the
/// schema is missing.
/// </para>
/// <para>
/// Seeding runs as a hosted service rather than inline in <c>Program</c> so that it also runs
/// when the API is hosted by <c>WebApplicationFactory</c> in integration tests.
/// </para>
/// </remarks>
internal sealed class IdentityStartupService(
    IServiceScopeFactory scopeFactory,
    IHostEnvironment environment,
    ILogger<IdentityStartupService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var services = scope.ServiceProvider;

        if (environment.IsDevelopment())
        {
            var dbContext = services.GetRequiredService<ConstructionErpDbContext>();
            await dbContext.Database.MigrateAsync(cancellationToken);

            IdentityLog.MigrationsApplied(logger);
        }

        var seeder = services.GetRequiredService<IdentitySeeder>();

        await seeder.EnsureRolesAsync(cancellationToken);

        if (environment.IsDevelopment())
        {
            await seeder.EnsureBootstrapAdministratorAsync(cancellationToken);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
