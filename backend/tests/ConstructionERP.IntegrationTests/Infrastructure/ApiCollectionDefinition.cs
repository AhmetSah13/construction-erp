namespace ConstructionERP.IntegrationTests.Infrastructure;

/// <summary>
/// Shares a single PostgreSQL container across every integration-test class in the assembly.
/// </summary>
[CollectionDefinition(Name)]
public sealed class ApiCollectionDefinition : ICollectionFixture<PostgresDatabaseFixture>
{
    public const string Name = "Api";
}
