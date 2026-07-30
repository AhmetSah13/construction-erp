using Microsoft.EntityFrameworkCore;

namespace ConstructionERP.Infrastructure.Persistence;

/// <summary>
/// The single Entity Framework Core context for the application (ADR-001: one database).
/// </summary>
/// <remarks>
/// This context intentionally declares no entity sets. The bootstrap task establishes the
/// PostgreSQL connection and the readiness health check only; business entities, their
/// configuration and the first migration belong to the module tasks that follow.
/// </remarks>
public sealed class ConstructionErpDbContext(DbContextOptions<ConstructionErpDbContext> options)
    : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Entity configurations are discovered from this assembly as modules are added.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ConstructionErpDbContext).Assembly);
    }
}
