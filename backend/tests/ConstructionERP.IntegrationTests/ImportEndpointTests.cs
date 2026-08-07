using System.Net;
using ConstructionERP.Application.Inventory.Import;
using ConstructionERP.Domain.Inventory;
using ConstructionERP.Infrastructure.Persistence;
using ConstructionERP.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ConstructionERP.IntegrationTests;

[Collection(ApiCollectionDefinition.Name)]
public sealed class ImportEndpointTests(PostgresDatabaseFixture database) : IAsyncLifetime
{
    private static readonly DateTime UtcNow = new(2026, 8, 7, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly OpeningDate = new(2026, 8, 1);

    public async ValueTask InitializeAsync() => await database.ResetApplicationDataAsync();
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData("/api/inventory/import/products/preview")]
    [InlineData("/api/inventory/import/products/commit")]
    [InlineData("/api/inventory/import/opening-stock/preview")]
    [InlineData("/api/inventory/import/opening-stock/commit")]
    public async Task EveryEndpoint_RejectsUnauthenticatedRequests(string path)
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        using var response = await client.PostCsvAsync(path, "Code,Name,UnitCode,Barcode\n");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ProductImport_Preview_WritesNothing()
    {
        await CreateUnitAsync("AD-U");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var csv = "Code,Name,UnitCode,Barcode\nP-1,Product 1,AD-U,\nP-2,Product 2,AD-U,BC-2\n";

        using var response = await client.PostCsvAsync(
            "/api/inventory/import/products/preview", csv);
        response.EnsureSuccessStatusCode();
        var result = await response.ReadAsync<ProductImportPreviewResult>();

        Assert.Equal(2, result.RowCount);
        Assert.Equal(2, result.NewCount);
        Assert.Equal(0, result.ErrorCount);

        await using var dbContext = CreateDbContext();
        Assert.Equal(0, await dbContext.Products.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ProductImport_Commit_CreatesProductsAndRepeatUploadDoesNotDuplicate()
    {
        await CreateUnitAsync("AD-U");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var csv = "Code,Name,UnitCode,Barcode\nP-1,Product 1,AD-U,\nP-2,Product 2,AD-U,BC-2\n";

        using var first = await client.PostCsvAsync("/api/inventory/import/products/commit", csv);
        first.EnsureSuccessStatusCode();
        var firstResult = await first.ReadAsync<ProductImportCommitResult>();
        Assert.False(firstResult.AlreadyImported);
        Assert.Equal(2, firstResult.CreatedCount);

        await using (var dbContext = CreateDbContext())
        {
            Assert.Equal(2, await dbContext.Products.CountAsync(TestContext.Current.CancellationToken));
        }

        using var repeat = await client.PostCsvAsync("/api/inventory/import/products/commit", csv);
        repeat.EnsureSuccessStatusCode();
        var repeatResult = await repeat.ReadAsync<ProductImportCommitResult>();
        Assert.True(repeatResult.AlreadyImported);
        Assert.Equal(firstResult.BatchId, repeatResult.BatchId);

        await using (var dbContext = CreateDbContext())
        {
            Assert.Equal(2, await dbContext.Products.CountAsync(TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task ProductImport_Commit_RowErrorBlocksTheWholeFile()
    {
        await CreateUnitAsync("AD-U");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        // Row 2 names a unit code that does not exist.
        var csv = "Code,Name,UnitCode,Barcode\nP-1,Product 1,AD-U,\nP-2,Product 2,MISSING-UNIT,\n";

        using var response = await client.PostCsvAsync("/api/inventory/import/products/commit", csv);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.ReadProblemAsync();
        Assert.NotNull(problem.Errors);
        Assert.Contains("row3", problem.Errors!.Keys);

        await using var dbContext = CreateDbContext();
        Assert.Equal(0, await dbContext.Products.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ProductImport_Commit_MalformedCsv_ReturnsTurkishFileError()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();

        using var response = await client.PostCsvAsync(
            "/api/inventory/import/products/commit", "Code,Name,UnitCode,Barcode\nP-1,\"unterminated\n");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.ReadProblemAsync();
        Assert.Contains("tırnak", problem.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task OpeningStockImport_Preview_WritesNothing()
    {
        var masters = await CreateMastersAsync("OI-PREV");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var csv = OpeningStockCsv(masters);

        using var response = await client.PostCsvAsync(
            "/api/inventory/import/opening-stock/preview",
            csv,
            formFields: new Dictionary<string, string> { ["openingDate"] = OpeningDate.ToString("yyyy-MM-dd") });
        response.EnsureSuccessStatusCode();
        var result = await response.ReadAsync<OpeningStockImportPreviewResult>();

        Assert.Equal(1, result.RowCount);
        Assert.Equal(0, result.ErrorCount);

        await using var dbContext = CreateDbContext();
        Assert.Equal(0, await dbContext.StockDocuments.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, await dbContext.StockMovements.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task OpeningStockImport_Commit_PostsOneDocumentWithTheSameMovementsAsManualEntry()
    {
        var masters = await CreateMastersAsync("OI-COMMIT");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var csv = OpeningStockCsv(masters);
        var formFields = new Dictionary<string, string>
        {
            ["openingDate"] = OpeningDate.ToString("yyyy-MM-dd"),
            ["note"] = "Açılış stoku içe aktarma testi.",
        };

        using var response = await client.PostCsvAsync(
            "/api/inventory/import/opening-stock/commit", csv, formFields: formFields);
        response.EnsureSuccessStatusCode();
        var result = await response.ReadAsync<OpeningStockImportCommitResult>();

        Assert.False(result.AlreadyImported);
        Assert.NotNull(result.StockDocumentId);
        Assert.Equal(1, result.LineCount);

        await using var dbContext = CreateDbContext();
        var document = await dbContext.StockDocuments.AsNoTracking()
            .SingleAsync(item => item.Id == result.StockDocumentId, TestContext.Current.CancellationToken);
        Assert.Equal(StockDocumentStatus.Posted, document.Status);
        Assert.Equal(StockDocumentType.OpeningStock, document.Type);

        var movement = await dbContext.StockMovements.AsNoTracking()
            .SingleAsync(
                item => item.SourceDocumentId == result.StockDocumentId,
                TestContext.Current.CancellationToken);
        Assert.Equal(10m, movement.SignedQuantity);
        Assert.Equal(masters.Product.Id, movement.ProductId);
        Assert.Equal(masters.Warehouse.Id, movement.WarehouseId);
    }

    [Fact]
    public async Task OpeningStockImport_RepeatUpload_DoesNotDuplicateTheDocument()
    {
        var masters = await CreateMastersAsync("OI-REPEAT");
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = await factory.CreateAdministratorClientAsync();
        var csv = OpeningStockCsv(masters);
        var formFields = new Dictionary<string, string>
        {
            ["openingDate"] = OpeningDate.ToString("yyyy-MM-dd"),
            ["note"] = "Açılış stoku içe aktarma testi.",
        };

        using var first = await client.PostCsvAsync(
            "/api/inventory/import/opening-stock/commit", csv, formFields: formFields);
        first.EnsureSuccessStatusCode();
        var firstResult = await first.ReadAsync<OpeningStockImportCommitResult>();

        using var repeat = await client.PostCsvAsync(
            "/api/inventory/import/opening-stock/commit", csv, formFields: formFields);
        repeat.EnsureSuccessStatusCode();
        var repeatResult = await repeat.ReadAsync<OpeningStockImportCommitResult>();

        Assert.True(repeatResult.AlreadyImported);
        Assert.Equal(firstResult.StockDocumentId, repeatResult.StockDocumentId);

        await using var dbContext = CreateDbContext();
        Assert.Equal(1, await dbContext.StockDocuments.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(1, await dbContext.StockMovements.CountAsync(TestContext.Current.CancellationToken));
    }

    private static string OpeningStockCsv(Masters masters) =>
        $"ProductCode,WarehouseCode,Quantity,UnitCost\n{masters.Product.Code},{masters.Warehouse.Code},10,25.50\n";

    private async Task CreateUnitAsync(string code)
    {
        await using var dbContext = CreateDbContext();
        dbContext.UnitsOfMeasure.Add(UnitOfMeasure.Create(new UnitOfMeasureDetails(code, $"Unit {code}"), UtcNow));
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<Masters> CreateMastersAsync(string suffix)
    {
        await using var dbContext = CreateDbContext();
        var unit = UnitOfMeasure.Create(new UnitOfMeasureDetails($"U-{suffix}", $"Unit {suffix}"), UtcNow);
        var product = Product.Create(new ProductDetails($"P-{suffix}", $"Product {suffix}", unit.Id), UtcNow);
        var warehouse = Warehouse.Create(new WarehouseDetails($"W-{suffix}", $"Warehouse {suffix}"), UtcNow);
        dbContext.AddRange(unit, product, warehouse);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);
        return new(product, warehouse);
    }

    private ConstructionErpDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<ConstructionErpDbContext>()
            .UseNpgsql(database.ConnectionString)
            .Options);

    private sealed record Masters(Product Product, Warehouse Warehouse);
}
