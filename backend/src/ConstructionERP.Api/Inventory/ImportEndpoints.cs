using ConstructionERP.Api.Validation;
using ConstructionERP.Application.Inventory.Import;
using ConstructionERP.Application.Security;
using Microsoft.AspNetCore.Mvc;

namespace ConstructionERP.Api.Inventory;

/// <summary>
/// The product and opening-stock CSV import HTTP surface (INV-08).
/// </summary>
/// <remarks>
/// Every endpoint here accepts <c>multipart/form-data</c> — the first upload surface in the
/// API — because a CSV file, unlike every other request body in this application, is not JSON.
/// The antiforgery header requirement is unchanged: the client still sends the token from
/// <c>GET /api/auth/csrf</c>, since <see cref="Authentication.AntiforgeryValidationMiddleware"/>
/// validates every unsafe method regardless of content type.
/// </remarks>
public static class ImportEndpoints
{
    /// <summary>Comfortably above any pilot migration file; rejects an obviously wrong upload.</summary>
    private const long MaxFileSizeBytes = 10 * 1024 * 1024;

    public static IEndpointRouteBuilder MapImportEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var group = endpoints.MapGroup("/api/inventory/import").WithTags("Inventory");

        group.MapPost("/products/preview", PreviewProductsAsync)
            .RequireAuthorization(Permissions.Inventory.Import.Read)
            .DisableAntiforgery()
            .WithName("PreviewProductImport")
            .WithSummary("Validates a product import CSV without writing anything.");

        group.MapPost("/products/commit", CommitProductsAsync)
            .RequireAuthorization(Permissions.Inventory.Import.Create)
            .DisableAntiforgery()
            .WithName("CommitProductImport")
            .WithSummary("Creates products from a CSV file through the authoritative product service.");

        group.MapPost("/opening-stock/preview", PreviewOpeningStockAsync)
            .RequireAuthorization(Permissions.Inventory.Import.Read)
            .DisableAntiforgery()
            .WithName("PreviewOpeningStockImport")
            .WithSummary("Validates an opening-stock import CSV without writing anything.");

        group.MapPost("/opening-stock/commit", CommitOpeningStockAsync)
            .RequireAuthorization(Permissions.Inventory.Import.Create)
            .DisableAntiforgery()
            .WithName("CommitOpeningStockImport")
            .WithSummary(
                "Creates and posts one opening-stock document from a CSV file through the "
                + "authoritative stock document service.");

        return endpoints;
    }

    private static async Task<IResult> PreviewProductsAsync(
        IFormFile file,
        ProductImportService importService,
        CancellationToken cancellationToken)
    {
        var contentOrError = await ReadTextAsync(file, cancellationToken);
        if (contentOrError.Error is { } sizeError)
        {
            return sizeError;
        }

        return (await importService.PreviewAsync(contentOrError.Content!, cancellationToken)).ToOkResult();
    }

    private static async Task<IResult> CommitProductsAsync(
        IFormFile file,
        ProductImportService importService,
        CancellationToken cancellationToken)
    {
        var contentOrError = await ReadTextAsync(file, cancellationToken);
        if (contentOrError.Error is { } sizeError)
        {
            return sizeError;
        }

        return (await importService.CommitAsync(contentOrError.Content!, file.FileName, cancellationToken))
            .ToOkResult();
    }

    private static async Task<IResult> PreviewOpeningStockAsync(
        IFormFile file,
        [FromForm] DateOnly openingDate,
        OpeningStockImportService importService,
        CancellationToken cancellationToken)
    {
        var contentOrError = await ReadTextAsync(file, cancellationToken);
        if (contentOrError.Error is { } sizeError)
        {
            return sizeError;
        }

        return (await importService.PreviewAsync(contentOrError.Content!, openingDate, cancellationToken))
            .ToOkResult();
    }

    private static async Task<IResult> CommitOpeningStockAsync(
        IFormFile file,
        [FromForm] DateOnly openingDate,
        [FromForm] string note,
        OpeningStockImportService importService,
        CancellationToken cancellationToken)
    {
        var contentOrError = await ReadTextAsync(file, cancellationToken);
        if (contentOrError.Error is { } sizeError)
        {
            return sizeError;
        }

        return (await importService.CommitAsync(
                contentOrError.Content!, file.FileName, openingDate, note, cancellationToken))
            .ToOkResult();
    }

    private static async Task<(string? Content, IResult? Error)> ReadTextAsync(
        IFormFile file,
        CancellationToken cancellationToken)
    {
        if (file.Length == 0)
        {
            return (null, Results.Problem(
                title: "Dosya boş.",
                detail: "Yüklenen dosya boş. Şablona uygun bir CSV dosyası seçin.",
                statusCode: StatusCodes.Status400BadRequest));
        }

        if (file.Length > MaxFileSizeBytes)
        {
            return (null, Results.Problem(
                title: "Dosya çok büyük.",
                detail: $"Dosya en fazla {MaxFileSizeBytes / (1024 * 1024)} MB olabilir.",
                statusCode: StatusCodes.Status400BadRequest));
        }

        using var reader = new StreamReader(file.OpenReadStream(), System.Text.Encoding.UTF8);
        return (await reader.ReadToEndAsync(cancellationToken), null);
    }
}
