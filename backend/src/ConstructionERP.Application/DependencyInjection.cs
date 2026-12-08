using ConstructionERP.Application.Finance;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Application.Inventory.Import;
using ConstructionERP.Application.Parties;
using ConstructionERP.Application.Projects;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ConstructionERP.Application;

/// <summary>
/// Registers the use-case services and their request validators with the composition root in
/// ConstructionERP.Api.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // The clock is a dependency like any other, so that time-dependent behaviour can be
        // asserted without waiting for it. TimeProvider ships in the framework; no bespoke
        // IDateTimeProvider abstraction is introduced (CLAUDE.md rule 8).
        services.TryAddSingleton(TimeProvider.System);

        // Validators hold no state, so a single instance each is enough.
        services.AddValidatorsFromAssemblyContaining<ProjectWriteRequestValidator>(
            ServiceLifetime.Singleton);

        // Replaced by the messaging implementation when RabbitMQ is configured.
        services.TryAddScoped<IGoodsReceiptEventPublisher, NoOpGoodsReceiptEventPublisher>();

        services.AddScoped<ProjectService>();
        services.AddScoped<PartyService>();
        services.AddScoped<ExpenseService>();
        services.AddScoped<FinancialAccountService>();
        services.AddScoped<SupplierPaymentService>();
        services.AddScoped<FinanceSummaryService>();
        services.AddScoped<CustomerReceivableService>();
        services.AddScoped<CustomerCollectionService>();
        services.AddScoped<FinancialOpeningEntryService>();
        services.AddScoped<ProductService>();
        services.AddScoped<UnitOfMeasureService>();
        services.AddScoped<WarehouseService>();
        services.AddScoped<StockMovementService>();
        services.AddScoped<StockDocumentService>();
        services.AddScoped<StockValuationOpeningService>();
        services.AddScoped<GoodsReceiptService>();
        services.AddScoped<SupplierReturnService>();
        services.AddScoped<ProjectMaterialIssueService>();
        services.AddScoped<ProjectMaterialReturnService>();
        services.AddScoped<MaterialSaleService>();
        services.AddScoped<CustomerReturnService>();
        services.AddScoped<ProductImportService>();
        services.AddScoped<OpeningStockImportService>();

        return services;
    }
}
