using ConstructionERP.Application.Security;
using ConstructionERP.Infrastructure.Persistence;
using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.EntityFrameworkCore;

namespace ConstructionERP.Api.BackgroundJobs;

/// <summary>
/// Hangfire with PostgreSQL storage (its own <c>hangfire</c> schema in the application database,
/// created by Hangfire itself, so EF Core migrations are unaffected).
/// </summary>
public static class BackgroundJobSetup
{
    public const string DashboardPath = "/hangfire";

    public static void AddBackgroundJobs(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.Configure<BackgroundJobOptions>(
            builder.Configuration.GetSection(BackgroundJobOptions.SectionName));

        var options = GetOptions(builder.Configuration);
        if (!options.Enabled) return;

        builder.Services.AddScoped<OverdueReceivablesSummaryJob>();
        builder.Services.AddHangfire((serviceProvider, configuration) => configuration
            .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer()
            .UseRecommendedSerializerSettings()
            .UsePostgreSqlStorage(storage => storage.UseNpgsqlConnection(
                ResolveConnectionString(serviceProvider))));
        builder.Services.AddHangfireServer(server => server.WorkerCount = options.WorkerCount);
    }

    /// <summary>
    /// Registers (or updates) the recurring job and maps the dashboard. Re-running at every
    /// start is the intended way to change the schedule: <c>AddOrUpdate</c> is idempotent.
    /// </summary>
    public static void UseBackgroundJobs(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var options = GetOptions(app.Configuration);
        if (!options.Enabled) return;

        app.Services.GetRequiredService<IRecurringJobManager>().AddOrUpdate<OverdueReceivablesSummaryJob>(
            OverdueReceivablesSummaryJob.RecurringJobId,
            job => job.RunAsync(CancellationToken.None),
            options.OverdueReceivablesCron,
            new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });

        // The existing policy model decides who may open it; read-only, so the dashboard never
        // needs the antiforgery token the API requires for state-changing requests.
        app.MapHangfireDashboardWithAuthorizationPolicy(
            Permissions.Operations.BackgroundJobsView,
            DashboardPath,
            new DashboardOptions { IsReadOnlyFunc = _ => true });
    }

    // Taken from the DbContext rather than from configuration so Hangfire always uses the same
    // database the application does, including when a host re-points the DbContext.
    private static string ResolveConnectionString(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        return scope.ServiceProvider.GetRequiredService<ConstructionErpDbContext>()
            .Database.GetConnectionString()
            ?? throw new InvalidOperationException("The database connection string is not configured.");
    }

    private static BackgroundJobOptions GetOptions(IConfiguration configuration) =>
        configuration.GetSection(BackgroundJobOptions.SectionName).Get<BackgroundJobOptions>()
        ?? new BackgroundJobOptions();
}
