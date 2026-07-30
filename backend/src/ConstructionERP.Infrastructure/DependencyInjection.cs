using ConstructionERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ConstructionERP.Infrastructure;

/// <summary>
/// Registers infrastructure services with the composition root in ConstructionERP.Api.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// The configuration key holding the single PostgreSQL connection string.
    /// </summary>
    public const string DatabaseConnectionStringName = "ConstructionErpDb";

    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var connectionString = configuration.GetConnectionString(DatabaseConnectionStringName);

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Connection string '{DatabaseConnectionStringName}' is not configured. " +
                $"Set ConnectionStrings__{DatabaseConnectionStringName} or configure it in appsettings.");
        }

        // Connection resiliency (EnableRetryOnFailure) is deliberately not enabled yet: a
        // retrying execution strategy changes how user-initiated transactions must be written,
        // which interacts with the atomicity rule for financial operations (CLAUDE.md rule 18).
        services.AddDbContext<ConstructionErpDbContext>(options =>
            options.UseNpgsql(connectionString));

        return services;
    }
}
