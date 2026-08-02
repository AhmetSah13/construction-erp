using ConstructionERP.Infrastructure.Persistence;
using ConstructionERP.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Respawn;
using Respawn.Graph;
using Testcontainers.PostgreSql;

namespace ConstructionERP.IntegrationTests.Infrastructure;

/// <summary>
/// Starts one real PostgreSQL container for the whole integration-test run, migrates it, and
/// resets the business tables between tests that write data.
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

    private Respawner? _respawner;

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

        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();

        _respawner = await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.Postgres,
            SchemasToInclude = ["public"],
            TablesToIgnore =
            [
                // Deleting the applied-migrations log would make the schema look unmigrated.
                new Table("public", "__EFMigrationsHistory"),

                // The seeded administrator is shared, read-only fixture data that every
                // authenticated test signs in as. Preserving it keeps the authentication tests
                // working and avoids paying for a password hash per test.
                new Table("public", "AspNetRoles"),
                new Table("public", "AspNetRoleClaims"),
                new Table("public", "AspNetUsers"),
                new Table("public", "AspNetUserClaims"),
                new Table("public", "AspNetUserLogins"),
                new Table("public", "AspNetUserRoles"),
                new Table("public", "AspNetUserTokens"),
            ],
        });
    }

    /// <summary>
    /// Deletes every business row, leaving the schema and the seeded administrator in place.
    /// </summary>
    /// <remarks>
    /// Tests that write data call this before they run, so the outcome of a test never depends
    /// on which tests ran before it (ADR-004 follow-up). The whole integration assembly shares
    /// one xUnit collection, so no two test classes run concurrently and a reset can never
    /// remove rows a parallel test is relying on.
    /// </remarks>
    public async Task ResetApplicationDataAsync()
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();

        await _respawner!.ResetAsync(connection);

        // Respawn clears business tables, including HasData rows. Restore the authoritative
        // default warehouse so every isolated test sees the same post-migration baseline.
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO "Warehouses"
                ("Id", "Code", "NormalizedCode", "Name", "IsArchived", "CreatedAtUtc", "UpdatedAtUtc")
            VALUES
                (@id, @code, @normalizedCode, @name, false, @timestamp, @timestamp)
            ON CONFLICT ("Id") DO NOTHING;
            """;
        command.Parameters.AddWithValue("id", Warehouse.DefaultId);
        command.Parameters.AddWithValue("code", Warehouse.DefaultCode);
        command.Parameters.AddWithValue("normalizedCode", Warehouse.NormalizeCode(Warehouse.DefaultCode));
        command.Parameters.AddWithValue("name", Warehouse.DefaultName);
        command.Parameters.AddWithValue(
            "timestamp",
            new DateTime(2026, 8, 2, 0, 0, 0, DateTimeKind.Utc));
        await command.ExecuteNonQueryAsync();
    }

    public async ValueTask DisposeAsync()
    {
        Environment.SetEnvironmentVariable(EmailVariable, null);
        Environment.SetEnvironmentVariable(PasswordVariable, null);
        Environment.SetEnvironmentVariable(DisplayNameVariable, null);

        await _container.DisposeAsync();
    }
}
