namespace ConstructionERP.Application.Security;

/// <summary>
/// The named business permissions the API authorizes against. Each name is also the name of
/// an authorization policy registered by ConstructionERP.Api.
/// </summary>
/// <remarks>
/// Permissions are separate from <see cref="ApplicationRoles"/> on purpose. A role is who
/// someone is; a permission is what an endpoint requires. In this version the Administrator
/// role satisfies every permission, but endpoints already name the permission, so narrower
/// roles can be introduced later without touching a single endpoint.
/// </remarks>
public static class Permissions
{
    public static class Projects
    {
        public const string Read = "Projects.Read";
        public const string Create = "Projects.Create";
        public const string Update = "Projects.Update";
        public const string Archive = "Projects.Archive";
        public const string Restore = "Projects.Restore";
    }

    public static class Parties
    {
        public const string Read = "Parties.Read";
        public const string Create = "Parties.Create";
        public const string Update = "Parties.Update";
        public const string Archive = "Parties.Archive";
        public const string Restore = "Parties.Restore";
    }

    public static class Finance
    {
        public static class Expenses
        {
            public const string Read = "Finance.Expenses.Read";
            public const string Create = "Finance.Expenses.Create";
            public const string Update = "Finance.Expenses.Update";
            public const string Post = "Finance.Expenses.Post";
            public const string Reverse = "Finance.Expenses.Reverse";
        }

        public static class Accounts
        {
            public const string Read = "Finance.Accounts.Read";
            public const string Create = "Finance.Accounts.Create";
            public const string Update = "Finance.Accounts.Update";
            public const string Archive = "Finance.Accounts.Archive";
        }

        public static class Payments
        {
            public const string Read = "Finance.Payments.Read";
            public const string Create = "Finance.Payments.Create";
            public const string Update = "Finance.Payments.Update";
            public const string Post = "Finance.Payments.Post";
            public const string Reverse = "Finance.Payments.Reverse";
        }

        public static class Receivables
        {
            public const string Read = "Finance.Receivables.Read";
            public const string Create = "Finance.Receivables.Create";
            public const string Update = "Finance.Receivables.Update";
            public const string Post = "Finance.Receivables.Post";
            public const string Reverse = "Finance.Receivables.Reverse";
        }

        public static class Collections
        {
            public const string Read = "Finance.Collections.Read";
            public const string Create = "Finance.Collections.Create";
            public const string Update = "Finance.Collections.Update";
            public const string Post = "Finance.Collections.Post";
            public const string Reverse = "Finance.Collections.Reverse";
        }

        /// <summary>Financial onboarding: opening supplier, customer and account positions.</summary>
        public static class OpeningEntries
        {
            public const string Read = "Finance.OpeningEntries.Read";
            public const string Create = "Finance.OpeningEntries.Create";
            public const string Update = "Finance.OpeningEntries.Update";
            public const string Post = "Finance.OpeningEntries.Post";
            public const string Reverse = "Finance.OpeningEntries.Reverse";
        }
    }

    public static class Inventory
    {
        public static class Products
        {
            public const string Read = "Inventory.Products.Read";
            public const string Create = "Inventory.Products.Create";
            public const string Update = "Inventory.Products.Update";
            public const string Archive = "Inventory.Products.Archive";
            public const string Restore = "Inventory.Products.Restore";
        }

        public static class UnitsOfMeasure
        {
            public const string Read = "Inventory.UnitsOfMeasure.Read";
            public const string Create = "Inventory.UnitsOfMeasure.Create";
            public const string Update = "Inventory.UnitsOfMeasure.Update";
            public const string Archive = "Inventory.UnitsOfMeasure.Archive";
            public const string Restore = "Inventory.UnitsOfMeasure.Restore";
        }

        public static class Warehouses
        {
            public const string Read = "Inventory.Warehouses.Read";
            public const string Create = "Inventory.Warehouses.Create";
            public const string Update = "Inventory.Warehouses.Update";
            public const string Archive = "Inventory.Warehouses.Archive";
            public const string Restore = "Inventory.Warehouses.Restore";
        }

        public static class Stock
        {
            public const string Read = "Inventory.Stock.Read";
            public const string Create = "Inventory.Stock.Create";
            public const string Update = "Inventory.Stock.Update";
            public const string Post = "Inventory.Stock.Post";
            public const string Reverse = "Inventory.Stock.Reverse";
        }

        /// <summary>
        /// The valuation cutover is authorized separately from ordinary stock work: posting it
        /// changes how every later stock movement is valued, for the whole business, once.
        /// </summary>
        public static class Valuation
        {
            public const string Read = "Inventory.Valuation.Read";
            public const string Create = "Inventory.Valuation.Create";
            public const string Update = "Inventory.Valuation.Update";
            public const string Post = "Inventory.Valuation.Post";
            public const string Reverse = "Inventory.Valuation.Reverse";
        }

        public static class Purchasing
        {
            public const string Read = "Inventory.Purchasing.Read";
            public const string Create = "Inventory.Purchasing.Create";
            public const string Update = "Inventory.Purchasing.Update";
            public const string Post = "Inventory.Purchasing.Post";
            public const string Reverse = "Inventory.Purchasing.Reverse";
        }

        /// <summary>
        /// Returning received material is authorized separately from receiving it: it removes
        /// stock and credits a supplier payable, so it is not implied by receipt permissions.
        /// </summary>
        public static class SupplierReturns
        {
            public const string Read = "Inventory.SupplierReturns.Read";
            public const string Create = "Inventory.SupplierReturns.Create";
            public const string Update = "Inventory.SupplierReturns.Update";
            public const string Post = "Inventory.SupplierReturns.Post";
            public const string Reverse = "Inventory.SupplierReturns.Reverse";
        }

        /// <summary>
        /// Issuing warehouse material to a project and its return are authorized separately from
        /// purchasing: they charge a project cost and touch no supplier or payable.
        /// </summary>
        public static class ProjectMaterialIssues
        {
            public const string Read = "Inventory.ProjectMaterialIssues.Read";
            public const string Create = "Inventory.ProjectMaterialIssues.Create";
            public const string Update = "Inventory.ProjectMaterialIssues.Update";
            public const string Post = "Inventory.ProjectMaterialIssues.Post";
            public const string Reverse = "Inventory.ProjectMaterialIssues.Reverse";
        }

        public static class ProjectMaterialReturns
        {
            public const string Read = "Inventory.ProjectMaterialReturns.Read";
            public const string Create = "Inventory.ProjectMaterialReturns.Create";
            public const string Update = "Inventory.ProjectMaterialReturns.Update";
            public const string Post = "Inventory.ProjectMaterialReturns.Post";
            public const string Reverse = "Inventory.ProjectMaterialReturns.Reverse";
        }

        /// <summary>
        /// Selling warehouse material to a customer and its return are authorized separately from
        /// purchasing and project issue: they raise a customer receivable, not a supplier payable
        /// or project cost (ADR-011 INV-07).
        /// </summary>
        public static class MaterialSales
        {
            public const string Read = "Inventory.MaterialSales.Read";
            public const string Create = "Inventory.MaterialSales.Create";
            public const string Update = "Inventory.MaterialSales.Update";
            public const string Post = "Inventory.MaterialSales.Post";
            public const string Reverse = "Inventory.MaterialSales.Reverse";
        }

        public static class CustomerReturns
        {
            public const string Read = "Inventory.CustomerReturns.Read";
            public const string Create = "Inventory.CustomerReturns.Create";
            public const string Update = "Inventory.CustomerReturns.Update";
            public const string Post = "Inventory.CustomerReturns.Post";
            public const string Reverse = "Inventory.CustomerReturns.Reverse";
        }

        /// <summary>
        /// Product and opening-stock CSV import (INV-08). Preview only reads; committing writes
        /// through the same authoritative Product/UnitOfMeasure/Warehouse and opening-stock
        /// services manual entry uses, so it is authorized like any other creating action.
        /// </summary>
        public static class Import
        {
            public const string Read = "Inventory.Import.Read";
            public const string Create = "Inventory.Import.Create";
        }
    }

    /// <summary>Operational (non-business-data) capabilities.</summary>
    public static class Operations
    {
        /// <summary>Read-only access to the Hangfire background-job dashboard.</summary>
        public const string BackgroundJobsView = "Operations.BackgroundJobs.View";    }

    /// <summary>Every permission that must have a registered policy.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        Projects.Read,
        Projects.Create,
        Projects.Update,
        Projects.Archive,
        Projects.Restore,
        Parties.Read,
        Parties.Create,
        Parties.Update,
        Parties.Archive,
        Parties.Restore,
        Finance.Expenses.Read,
        Finance.Expenses.Create,
        Finance.Expenses.Update,
        Finance.Expenses.Post,
        Finance.Expenses.Reverse,
        Finance.Accounts.Read,
        Finance.Accounts.Create,
        Finance.Accounts.Update,
        Finance.Accounts.Archive,
        Finance.Payments.Read,
        Finance.Payments.Create,
        Finance.Payments.Update,
        Finance.Payments.Post,
        Finance.Payments.Reverse,
        Finance.Receivables.Read,
        Finance.Receivables.Create,
        Finance.Receivables.Update,
        Finance.Receivables.Post,
        Finance.Receivables.Reverse,
        Finance.Collections.Read,
        Finance.Collections.Create,
        Finance.Collections.Update,
        Finance.Collections.Post,
        Finance.Collections.Reverse,
        Finance.OpeningEntries.Read,
        Finance.OpeningEntries.Create,
        Finance.OpeningEntries.Update,
        Finance.OpeningEntries.Post,
        Finance.OpeningEntries.Reverse,
        Inventory.Products.Read,
        Inventory.Products.Create,
        Inventory.Products.Update,
        Inventory.Products.Archive,
        Inventory.Products.Restore,
        Inventory.UnitsOfMeasure.Read,
        Inventory.UnitsOfMeasure.Create,
        Inventory.UnitsOfMeasure.Update,
        Inventory.UnitsOfMeasure.Archive,
        Inventory.UnitsOfMeasure.Restore,
        Inventory.Warehouses.Read,
        Inventory.Warehouses.Create,
        Inventory.Warehouses.Update,
        Inventory.Warehouses.Archive,
        Inventory.Warehouses.Restore,
        Inventory.Stock.Read,
        Inventory.Stock.Create,
        Inventory.Stock.Update,
        Inventory.Stock.Post,
        Inventory.Stock.Reverse,
        Inventory.Valuation.Read,
        Inventory.Valuation.Create,
        Inventory.Valuation.Update,
        Inventory.Valuation.Post,
        Inventory.Valuation.Reverse,
        Inventory.Purchasing.Read,
        Inventory.Purchasing.Create,
        Inventory.Purchasing.Update,
        Inventory.Purchasing.Post,
        Inventory.Purchasing.Reverse,
        Inventory.SupplierReturns.Read,
        Inventory.SupplierReturns.Create,
        Inventory.SupplierReturns.Update,
        Inventory.SupplierReturns.Post,
        Inventory.SupplierReturns.Reverse,
        Inventory.ProjectMaterialIssues.Read,
        Inventory.ProjectMaterialIssues.Create,
        Inventory.ProjectMaterialIssues.Update,
        Inventory.ProjectMaterialIssues.Post,
        Inventory.ProjectMaterialIssues.Reverse,
        Inventory.ProjectMaterialReturns.Read,
        Inventory.ProjectMaterialReturns.Create,
        Inventory.ProjectMaterialReturns.Update,
        Inventory.ProjectMaterialReturns.Post,
        Inventory.ProjectMaterialReturns.Reverse,
        Inventory.MaterialSales.Read,
        Inventory.MaterialSales.Create,
        Inventory.MaterialSales.Update,
        Inventory.MaterialSales.Post,
        Inventory.MaterialSales.Reverse,
        Inventory.CustomerReturns.Read,
        Inventory.CustomerReturns.Create,
        Inventory.CustomerReturns.Update,
        Inventory.CustomerReturns.Post,
        Inventory.CustomerReturns.Reverse,
        Inventory.Import.Read,
        Inventory.Import.Create,
        Operations.BackgroundJobsView,
    ];
}
