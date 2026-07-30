using ConstructionERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace ConstructionERP.IntegrationTests.Infrastructure;

/// <summary>
/// Starts one real PostgreSQL container for the whole integration-test run and migrates it.
/// </summary>
/// <remarks>
/// ADR-002 and ADR-004 require integration tests to run against PostgreSQL. There is no
/// in-memory fallback: if Docker is unavailable these tests fail rather than silently
/// testing a different database engine.
/// </remarks>
public sealed class PostgresDatabaseFixture : IAsyncLifetime
{
    /// <summary>
    /// Credentials the Development bootstrap seeder uses during the test run.
    /// </summary>
    /// <remarks>
    /// Not a secret: it exists only inside a throwaway container that is destroyed when the run
    /// ends. It is written here rather than in configuration so that the test suite exercises
    /// the same environment-variable path a developer uses (CLAUDE.md rule 13).
    /// </remarks>
    public const string AdministratorEmail = "bootstrap.admin@construction-erp.test";

    public const string AdministratorPassword = "Integration-Test-Pw-1";

    public const string AdministratorDisplayName = "Bootstrap Administrator";

    private const string EmailVariable = "Identity__BootstrapAdministrator__Email";
    private const string PasswordVariable = "Identity__BootstrapAdministrator__Password";
    private const string DisplayNameVariable = "Identity__BootstrapAdministrator__DisplayName";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine")
        .WithDatabase("construction_erp_tests")
        .WithUsername("construction_erp_tests")
        .WithPassword("construction_erp_tests")
        .Build();

    public string ConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();

        // Environment variables rather than WebApplicationFactory configuration: Program.cs
        // reads configuration eagerly while the WebApplicationBuilder is being composed, which
        // is before ConfigureAppConfiguration callbacks run. This is also the path a deployment
        // uses, so the seeder is exercised exactly as configured in production.
        Environment.SetEnvironmentVariable(EmailVariable, AdministratorEmail);
        Environment.SetEnvironmentVariable(PasswordVariable, AdministratorPassword);
        Environment.SetEnvironmentVariable(DisplayNameVariable, AdministratorDisplayName);

        var options = new DbContextOptionsBuilder<ConstructionErpDbContext>()
            .UseNpgsql(ConnectionString)
            .Options;

        await using var dbContext = new ConstructionErpDbContext(options);
        await dbContext.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync()
    {
        Environment.SetEnvironmentVariable(EmailVariable, null);
        Environment.SetEnvironmentVariable(PasswordVariable, null);
        Environment.SetEnvironmentVariable(DisplayNameVariable, null);

        await _container.DisposeAsync();
    }
}
