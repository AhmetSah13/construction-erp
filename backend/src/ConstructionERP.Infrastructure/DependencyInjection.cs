using ConstructionERP.Application.Finance;
using ConstructionERP.Application.Inventory;
using ConstructionERP.Application.Parties;
using ConstructionERP.Application.Projects;
using ConstructionERP.Infrastructure.Identity;
using ConstructionERP.Infrastructure.Persistence;
using ConstructionERP.Infrastructure.Persistence.Finance;
using ConstructionERP.Infrastructure.Persistence.Inventory;
using ConstructionERP.Infrastructure.Persistence.Parties;
using ConstructionERP.Infrastructure.Persistence.Projects;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ConstructionERP.Infrastructure;

/// <summary>
/// Registers infrastructure services with the composition root in ConstructionERP.Api.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// The configuration key holding the single PostgreSQL connection string.
    /// </summary>
    public const string DatabaseConnectionStringName = "ConstructionErpDb";

    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var connectionString = configuration.GetConnectionString(DatabaseConnectionStringName);

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Connection string '{DatabaseConnectionStringName}' is not configured. " +
                $"Set ConnectionStrings__{DatabaseConnectionStringName} or configure it in appsettings.");
        }

        // Connection resiliency (EnableRetryOnFailure) is deliberately not enabled yet: a
        // retrying execution strategy changes how user-initiated transactions must be written,
        // which interacts with the atomicity rule for financial operations (CLAUDE.md rule 18).
        services.AddDbContext<ConstructionErpDbContext>(options =>
            options.UseNpgsql(connectionString));

        services.AddIdentityPersistence(configuration);

        // One registration per aggregate. There is no generic repository (CLAUDE.md rule 7):
        // each contract exposes only the queries its use cases actually need.
        services.AddScoped<IProjectRepository, ProjectRepository>();
        services.AddScoped<IPartyRepository, PartyRepository>();
        services.AddScoped<IExpenseRepository, ExpenseRepository>();
        services.AddScoped<IFinancialAccountRepository, FinancialAccountRepository>();
        services.AddScoped<ISupplierPaymentRepository, SupplierPaymentRepository>();
        services.AddScoped<IFinanceSummaryRepository, FinanceSummaryRepository>();
        services.AddScoped<ICustomerReceivableRepository, CustomerReceivableRepository>();
        services.AddScoped<ICustomerCollectionRepository, CustomerCollectionRepository>();
        services.AddScoped<IFinancialOpeningEntryRepository, FinancialOpeningEntryRepository>();
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IUnitOfMeasureRepository, UnitOfMeasureRepository>();
        services.AddScoped<IWarehouseRepository, WarehouseRepository>();
        services.AddScoped<IStockMovementRepository, StockMovementRepository>();
        services.AddScoped<IStockDocumentRepository, StockDocumentRepository>();
        services.AddScoped<IStockValuationOpeningRepository, StockValuationOpeningRepository>();
        services.AddScoped<IGoodsReceiptRepository, GoodsReceiptRepository>();
        services.AddScoped<ISupplierReturnRepository, SupplierReturnRepository>();
        services.AddScoped<IProjectMaterialIssueRepository, ProjectMaterialIssueRepository>();
        services.AddScoped<IProjectMaterialReturnRepository, ProjectMaterialReturnRepository>();
        services.AddScoped<IMaterialSaleRepository, MaterialSaleRepository>();
        services.AddScoped<ICustomerReturnRepository, CustomerReturnRepository>();
        services.AddScoped<IImportBatchRepository, ImportBatchRepository>();

        return services;
    }

    /// <summary>
    /// Registers the ASP.NET Core Identity stores, managers and startup seeding.
    /// </summary>
    /// <remarks>
    /// <c>AddIdentityCore</c> rather than <c>AddIdentity</c>: it registers no authentication
    /// scheme, no cookie and no <c>SignInManager</c>. How a signed-in principal is transported
    /// is an HTTP concern and is configured by ConstructionERP.Api.
    /// </remarks>
    private static void AddIdentityPersistence(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<BootstrapAdministratorOptions>(
            configuration.GetSection(BootstrapAdministratorOptions.SectionName));

        services
            .AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;

                // The email address doubles as the user name, so the default allowed character
                // set has to accept '@' and '+'.
                options.User.AllowedUserNameCharacters =
                    "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._@+";

                // There is no email-sending flow yet, so confirmation is set by the seeder and
                // not required at sign-in. Revisit when invitations are implemented.
                options.SignIn.RequireConfirmedAccount = false;
                options.SignIn.RequireConfirmedEmail = false;

                options.Password.RequiredLength = 12;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = true;
                options.Password.RequiredUniqueChars = 4;

                // Online guessing is throttled by locking the account, not the IP address.
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<ApplicationRole>()
            .AddEntityFrameworkStores<ConstructionErpDbContext>();

        services.AddScoped<IdentitySeeder>();
        services.AddHostedService<IdentityStartupService>();
    }
}
