using ConstructionERP.Infrastructure;
using ConstructionERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ConstructionERP.IntegrationTests.Infrastructure;

/// <summary>
/// Hosts the real API in memory, pointed at the test PostgreSQL container.
/// </summary>
/// <remarks>
/// Only the connection string is overridden. The dependency-injection graph, middleware
/// pipeline and Entity Framework Core provider under test are the production ones.
/// <para>
/// <see cref="ConfigureWebHost"/>'s <c>ConfigureAppConfiguration</c> runs too late for
/// <c>WebApplication.CreateBuilder</c>: <c>AddInfrastructure</c> has already captured
/// <c>appsettings.Development.json</c> (<c>localhost:5433</c>). That port exists in local
/// Compose but not in CI, so readiness checks fail unless the DbContext is re-registered
/// here with the Testcontainers connection string.
/// </para>
/// <para>
/// <paramref name="testLogProvider"/> is optional and off by default: a test that needs to see
/// what the server actually logged for a bare 500 (the Problem Details body never carries
/// exception details) passes a <see cref="TestLogCapture"/> here rather than the API gaining any
/// new always-on diagnostic behavior.
/// </para>
/// </remarks>
public sealed class ApiFactory(
    string connectionString,
    ILoggerProvider? testLogProvider = null,
    Action<IServiceCollection>? configureServices = null,
    IReadOnlyDictionary<string, string?>? settings = null)
    : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureServices(services =>
        {
            RemoveDbContextRegistrations<ConstructionErpDbContext>(services);

            services.AddDbContext<ConstructionErpDbContext>((serviceProvider, options) =>
                options.UseConstructionErpNpgsql(serviceProvider, connectionString));

            // Last, so a test can replace a registration (for example the distributed cache).
            configureServices?.Invoke(services);
        });

        if (testLogProvider is not null)
        {
            builder.ConfigureLogging(logging => logging.AddProvider(testLogProvider));
        }
    }

    private static void RemoveDbContextRegistrations<TContext>(IServiceCollection services)
        where TContext : DbContext
    {
        // EF Core 9+ stores provider configuration on IDbContextOptionsConfiguration<T>.
        // Removing only DbContextOptions<T> leaves the original Npgsql registration in place.
        var toRemove = services
            .Where(static descriptor =>
                descriptor.ServiceType == typeof(TContext)
                || descriptor.ServiceType == typeof(DbContextOptions<TContext>)
                || descriptor.ServiceType == typeof(IDbContextOptionsConfiguration<TContext>))
            .ToList();

        foreach (var descriptor in toRemove)
        {
            services.Remove(descriptor);
        }
    }
}
