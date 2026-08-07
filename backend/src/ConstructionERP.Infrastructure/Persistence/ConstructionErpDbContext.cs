using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Inventory;
using ConstructionERP.Domain.Parties;
using ConstructionERP.Domain.Projects;
using ConstructionERP.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ConstructionERP.Infrastructure.Persistence;

/// <summary>
/// The single Entity Framework Core context for the application (ADR-001: one database).
/// </summary>
/// <remarks>
/// It derives from <see cref="IdentityDbContext{TUser,TRole,TKey}"/> so that the Identity
/// tables live in the same database and participate in the same transactions as the
/// business tables.
/// </remarks>
public sealed class ConstructionErpDbContext(DbContextOptions<ConstructionErpDbContext> options)
    : IdentityDbContext<ApplicationUser, ApplicationRole, Guid>(options)
{
    public DbSet<Project> Projects => Set<Project>();

    public DbSet<Party> Parties => Set<Party>();

    public DbSet<Expense> Expenses => Set<Expense>();

    public DbSet<FinancialMovement> FinancialMovements => Set<FinancialMovement>();

    public DbSet<FinancialAccount> FinancialAccounts => Set<FinancialAccount>();

    public DbSet<SupplierPayment> SupplierPayments => Set<SupplierPayment>();

    public DbSet<CustomerReceivable> CustomerReceivables => Set<CustomerReceivable>();

    public DbSet<CustomerCollection> CustomerCollections => Set<CustomerCollection>();

    public DbSet<FinancialOpeningEntry> FinancialOpeningEntries => Set<FinancialOpeningEntry>();

    public DbSet<Product> Products => Set<Product>();

    public DbSet<UnitOfMeasure> UnitsOfMeasure => Set<UnitOfMeasure>();

    public DbSet<Warehouse> Warehouses => Set<Warehouse>();

    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    public DbSet<StockDocument> StockDocuments => Set<StockDocument>();

    public DbSet<StockCostEntry> StockCostEntries => Set<StockCostEntry>();

    public DbSet<StockValuationOpening> StockValuationOpenings => Set<StockValuationOpening>();

    public DbSet<GoodsReceipt> GoodsReceipts => Set<GoodsReceipt>();

    public DbSet<SupplierReturn> SupplierReturns => Set<SupplierReturn>();

    public DbSet<ProjectMaterialIssue> ProjectMaterialIssues => Set<ProjectMaterialIssue>();

    public DbSet<ProjectMaterialReturn> ProjectMaterialReturns => Set<ProjectMaterialReturn>();

    public DbSet<MaterialSale> MaterialSales => Set<MaterialSale>();

    public DbSet<CustomerReturn> CustomerReturns => Set<CustomerReturn>();

    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        // Configures the ASP.NET Core Identity model first, so assembly configurations below
        // refine it rather than being overwritten by it.
        base.OnModelCreating(builder);

        // Entity configurations are discovered from this assembly as modules are added.
        builder.ApplyConfigurationsFromAssembly(typeof(ConstructionErpDbContext).Assembly);
    }
}
