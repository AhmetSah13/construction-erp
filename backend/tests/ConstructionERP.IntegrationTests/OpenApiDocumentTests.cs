using System.Net;
using System.Text.Json;
using ConstructionERP.IntegrationTests.Infrastructure;

namespace ConstructionERP.IntegrationTests;

[Collection(ApiCollectionDefinition.Name)]
public sealed class OpenApiDocumentTests(PostgresDatabaseFixture database)
{
    [Fact]
    public async Task OpenApiDocument_IsServed_InDevelopment()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        Assert.True(document.RootElement.TryGetProperty("openapi", out _));

        var info = document.RootElement.GetProperty("info");
        Assert.Equal("Construction ERP API", info.GetProperty("title").GetString());
        Assert.Equal("v1", info.GetProperty("version").GetString());
    }
}
