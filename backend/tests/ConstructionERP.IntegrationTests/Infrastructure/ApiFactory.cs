using ConstructionERP.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace ConstructionERP.IntegrationTests.Infrastructure;

/// <summary>
/// Hosts the real API in memory, pointed at the test PostgreSQL container.
/// </summary>
/// <remarks>
/// Only the connection string is overridden. The dependency-injection graph, middleware
/// pipeline and Entity Framework Core provider under test are the production ones.
/// </remarks>
public sealed class ApiFactory(string connectionString) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"ConnectionStrings:{DependencyInjection.DatabaseConnectionStringName}"] = connectionString,
            });
        });
    }
}
