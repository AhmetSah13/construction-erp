using Testcontainers.PostgreSql;

namespace ConstructionERP.IntegrationTests.Infrastructure;

/// <summary>
/// Starts one real PostgreSQL container for the whole integration-test run.
/// </summary>
/// <remarks>
/// ADR-002 and ADR-004 require integration tests to run against PostgreSQL. There is no
/// in-memory fallback: if Docker is unavailable these tests fail rather than silently
/// testing a different database engine.
/// </remarks>
public sealed class PostgresDatabaseFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine")
        .WithDatabase("construction_erp_tests")
        .WithUsername("construction_erp_tests")
        .WithPassword("construction_erp_tests")
        .Build();

    public string ConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();

        // No migration is applied: the bootstrap has no schema. When the first migration
        // exists, apply it here with ConstructionErpDbContext.Database.MigrateAsync().
    }

    public async ValueTask DisposeAsync()
    {
        await _container.DisposeAsync();
    }
}
