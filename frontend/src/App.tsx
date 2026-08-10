import { FileQuestion } from 'lucide-react';
import { useEffect, useState } from 'react';
import { Route, Routes } from 'react-router-dom';

import { ButtonLink } from './ui/Button';
import { EmptyState } from './ui/Feedback';
import AppLayout from './app/AppLayout';
import DashboardPage from './app/DashboardPage';
import LoginPage from './auth/LoginPage';
import { fetchCurrentUser, type AuthenticatedUser } from './auth/authApi';
import CustomerCollectionDetailPage from './finance/CustomerCollectionDetailPage';
import CustomerCollectionFormPage from './finance/CustomerCollectionFormPage';
import CustomerCollectionsListPage from './finance/CustomerCollectionsListPage';
import CustomerReceivableDetailPage from './finance/CustomerReceivableDetailPage';
import CustomerReceivableFormPage from './finance/CustomerReceivableFormPage';
import CustomerReceivablesListPage from './finance/CustomerReceivablesListPage';
import ExpenseDetailPage from './finance/ExpenseDetailPage';
import ExpenseFormPage from './finance/ExpenseFormPage';
import ExpensesListPage from './finance/ExpensesListPage';
import FinancialAccountDetailPage from './finance/FinancialAccountDetailPage';
import FinancialAccountFormPage from './finance/FinancialAccountFormPage';
import FinancialAccountsListPage from './finance/FinancialAccountsListPage';
import OpeningEntriesListPage from './finance/OpeningEntriesListPage';
import OpeningEntryDetailPage from './finance/OpeningEntryDetailPage';
import OpeningEntryFormPage from './finance/OpeningEntryFormPage';
import SupplierPaymentDetailPage from './finance/SupplierPaymentDetailPage';
import SupplierPaymentFormPage from './finance/SupplierPaymentFormPage';
import SupplierPaymentsListPage from './finance/SupplierPaymentsListPage';
import GoodsReceiptDetailPage from './inventory/GoodsReceiptDetailPage';
import GoodsReceiptFormPage from './inventory/GoodsReceiptFormPage';
import GoodsReceiptsListPage from './inventory/GoodsReceiptsListPage';
import ImportPage from './inventory/ImportPage';
import InventoryWorkspacePage from './inventory/InventoryWorkspacePage';
import CustomerReturnDetailPage from './inventory/CustomerReturnDetailPage';
import CustomerReturnFormPage from './inventory/CustomerReturnFormPage';
import CustomerReturnsListPage from './inventory/CustomerReturnsListPage';
import MaterialSaleDetailPage from './inventory/MaterialSaleDetailPage';
import MaterialSaleFormPage from './inventory/MaterialSaleFormPage';
import MaterialSalesListPage from './inventory/MaterialSalesListPage';
import ProductDetailPage from './inventory/ProductDetailPage';
import ProductFormPage from './inventory/ProductFormPage';
import ProductsListPage from './inventory/ProductsListPage';
import ProjectMaterialIssueDetailPage from './inventory/ProjectMaterialIssueDetailPage';
import ProjectMaterialIssueFormPage from './inventory/ProjectMaterialIssueFormPage';
import ProjectMaterialIssuesListPage from './inventory/ProjectMaterialIssuesListPage';
import ProjectMaterialReturnDetailPage from './inventory/ProjectMaterialReturnDetailPage';
import ProjectMaterialReturnFormPage from './inventory/ProjectMaterialReturnFormPage';
import ProjectMaterialReturnsListPage from './inventory/ProjectMaterialReturnsListPage';
import StockDocumentDetailPage from './inventory/StockDocumentDetailPage';
import StockDocumentFormPage from './inventory/StockDocumentFormPage';
import StockDocumentsListPage from './inventory/StockDocumentsListPage';
import SupplierReturnDetailPage from './inventory/SupplierReturnDetailPage';
import SupplierReturnFormPage from './inventory/SupplierReturnFormPage';
import SupplierReturnsListPage from './inventory/SupplierReturnsListPage';
import UnitOfMeasureDetailPage from './inventory/UnitOfMeasureDetailPage';
import UnitOfMeasureFormPage from './inventory/UnitOfMeasureFormPage';
import UnitsOfMeasureListPage from './inventory/UnitsOfMeasureListPage';
import WarehouseDetailPage from './inventory/WarehouseDetailPage';
import WarehouseFormPage from './inventory/WarehouseFormPage';
import WarehousesListPage from './inventory/WarehousesListPage';
import PartiesListPage from './parties/PartiesListPage';
import PurchasingWorkspacePage from './purchasing/PurchasingWorkspacePage';
import PartyDetailPage from './parties/PartyDetailPage';
import PartyFormPage from './parties/PartyFormPage';
import ProjectDetailPage from './projects/ProjectDetailPage';
import ProjectFormPage from './projects/ProjectFormPage';
import ProjectsListPage from './projects/ProjectsListPage';

/**
 * The authenticated state is derived from the server on every load: the session cookie is
 * HttpOnly, so asking `/api/auth/me` is the only way for the client to know who it is.
 */
type AuthState =
  | { readonly status: 'loading' }
  | { readonly status: 'anonymous' }
  | { readonly status: 'authenticated'; readonly user: AuthenticatedUser };

export default function App() {
  const [state, setState] = useState<AuthState>({ status: 'loading' });

  useEffect(() => {
    let cancelled = false;

    void (async () => {
      let next: AuthState;

      try {
        const user = await fetchCurrentUser();

        next = user === null ? { status: 'anonymous' } : { status: 'authenticated', user };
      } catch {
        // An unreachable API is indistinguishable from no session for this decision; the login
        // form surfaces the real error when the user submits it.
        next = { status: 'anonymous' };
      }

      if (!cancelled) {
        setState(next);
      }
    })();

    return () => {
      cancelled = true;
    };
  }, []);

  if (state.status === 'loading') {
    return (
      <main className="flex min-h-dvh items-center justify-center bg-surface-sunken px-4">
        <p className="text-sm text-neutral-600" role="status">
          Oturum kontrol ediliyor…
        </p>
      </main>
    );
  }

  // Every page is behind authentication, so there is no route table for anonymous visitors:
  // they get the sign-in form whatever address they arrived at. The API enforces the same
  // rule, so a bookmarked URL cannot reveal anything either.
  if (state.status === 'anonymous') {
    return <LoginPage onSignedIn={(user) => setState({ status: 'authenticated', user })} />;
  }

  return (
    <Routes>
      <Route
        element={
          <AppLayout user={state.user} onSignedOut={() => setState({ status: 'anonymous' })} />
        }
      >
        <Route index element={<DashboardPage />} />

        <Route path="purchasing" element={<PurchasingWorkspacePage />} />
        <Route path="inventory" element={<InventoryWorkspacePage />} />

        <Route path="projects" element={<ProjectsListPage />} />
        <Route path="projects/new" element={<ProjectFormPage />} />
        <Route path="projects/:id" element={<ProjectDetailPage />} />
        <Route path="projects/:id/edit" element={<ProjectFormPage />} />

        <Route path="parties" element={<PartiesListPage />} />
        <Route path="parties/new" element={<PartyFormPage />} />
        <Route path="parties/:id" element={<PartyDetailPage />} />
        <Route path="parties/:id/edit" element={<PartyFormPage />} />

        <Route path="financial-accounts" element={<FinancialAccountsListPage />} />
        <Route path="financial-accounts/new" element={<FinancialAccountFormPage />} />
        <Route path="financial-accounts/:id" element={<FinancialAccountDetailPage />} />
        <Route path="financial-accounts/:id/edit" element={<FinancialAccountFormPage />} />

        <Route path="expenses" element={<ExpensesListPage />} />
        <Route path="expenses/new" element={<ExpenseFormPage />} />
        <Route path="expenses/:id" element={<ExpenseDetailPage />} />
        <Route path="expenses/:id/edit" element={<ExpenseFormPage />} />

        <Route path="payments" element={<SupplierPaymentsListPage />} />
        <Route path="payments/new" element={<SupplierPaymentFormPage />} />
        <Route path="payments/:id" element={<SupplierPaymentDetailPage />} />
        <Route path="payments/:id/edit" element={<SupplierPaymentFormPage />} />

        <Route path="customer-receivables" element={<CustomerReceivablesListPage />} />
        <Route path="customer-receivables/new" element={<CustomerReceivableFormPage />} />
        <Route path="customer-receivables/:id" element={<CustomerReceivableDetailPage />} />
        <Route path="customer-receivables/:id/edit" element={<CustomerReceivableFormPage />} />

        <Route path="customer-collections" element={<CustomerCollectionsListPage />} />
        <Route path="customer-collections/new" element={<CustomerCollectionFormPage />} />
        <Route path="customer-collections/:id" element={<CustomerCollectionDetailPage />} />
        <Route path="customer-collections/:id/edit" element={<CustomerCollectionFormPage />} />

        <Route path="opening-entries" element={<OpeningEntriesListPage />} />
        <Route path="opening-entries/new" element={<OpeningEntryFormPage />} />
        <Route path="opening-entries/:id" element={<OpeningEntryDetailPage />} />
        <Route path="opening-entries/:id/edit" element={<OpeningEntryFormPage />} />

        <Route path="inventory/products" element={<ProductsListPage />} />
        <Route path="inventory/products/new" element={<ProductFormPage />} />
        <Route path="inventory/products/:id" element={<ProductDetailPage />} />
        <Route path="inventory/products/:id/edit" element={<ProductFormPage />} />

        <Route path="inventory/units-of-measure" element={<UnitsOfMeasureListPage />} />
        <Route path="inventory/units-of-measure/new" element={<UnitOfMeasureFormPage />} />
        <Route path="inventory/units-of-measure/:id" element={<UnitOfMeasureDetailPage />} />
        <Route path="inventory/units-of-measure/:id/edit" element={<UnitOfMeasureFormPage />} />

        <Route path="inventory/warehouses" element={<WarehousesListPage />} />
        <Route path="inventory/warehouses/new" element={<WarehouseFormPage />} />
        <Route path="inventory/warehouses/:id" element={<WarehouseDetailPage />} />
        <Route path="inventory/warehouses/:id/edit" element={<WarehouseFormPage />} />

        <Route path="inventory/opening-stock" element={<StockDocumentsListPage type="OpeningStock" />} />
        <Route path="inventory/opening-stock/new" element={<StockDocumentFormPage type="OpeningStock" />} />
        <Route path="inventory/opening-stock/:id" element={<StockDocumentDetailPage type="OpeningStock" />} />
        <Route path="inventory/opening-stock/:id/edit" element={<StockDocumentFormPage type="OpeningStock" />} />

        <Route path="inventory/adjustments" element={<StockDocumentsListPage type="Adjustment" />} />
        <Route path="inventory/adjustments/new" element={<StockDocumentFormPage type="Adjustment" />} />
        <Route path="inventory/adjustments/:id" element={<StockDocumentDetailPage type="Adjustment" />} />
        <Route path="inventory/adjustments/:id/edit" element={<StockDocumentFormPage type="Adjustment" />} />

        <Route path="inventory/goods-receipts" element={<GoodsReceiptsListPage />} />
        <Route path="inventory/goods-receipts/new" element={<GoodsReceiptFormPage />} />
        <Route path="inventory/goods-receipts/:id" element={<GoodsReceiptDetailPage />} />
        <Route path="inventory/goods-receipts/:id/edit" element={<GoodsReceiptFormPage />} />

        <Route path="inventory/supplier-returns" element={<SupplierReturnsListPage />} />
        <Route path="inventory/supplier-returns/new" element={<SupplierReturnFormPage />} />
        <Route path="inventory/supplier-returns/:id" element={<SupplierReturnDetailPage />} />
        <Route path="inventory/supplier-returns/:id/edit" element={<SupplierReturnFormPage />} />

        <Route path="inventory/project-material-issues" element={<ProjectMaterialIssuesListPage />} />
        <Route path="inventory/project-material-issues/new" element={<ProjectMaterialIssueFormPage />} />
        <Route path="inventory/project-material-issues/:id" element={<ProjectMaterialIssueDetailPage />} />
        <Route
          path="inventory/project-material-issues/:id/edit"
          element={<ProjectMaterialIssueFormPage />}
        />

        <Route path="inventory/project-material-returns" element={<ProjectMaterialReturnsListPage />} />
        <Route path="inventory/project-material-returns/new" element={<ProjectMaterialReturnFormPage />} />
        <Route
          path="inventory/project-material-returns/:id"
          element={<ProjectMaterialReturnDetailPage />}
        />
        <Route
          path="inventory/project-material-returns/:id/edit"
          element={<ProjectMaterialReturnFormPage />}
        />

        <Route path="inventory/material-sales" element={<MaterialSalesListPage />} />
        <Route path="inventory/material-sales/new" element={<MaterialSaleFormPage />} />
        <Route path="inventory/material-sales/:id" element={<MaterialSaleDetailPage />} />
        <Route path="inventory/material-sales/:id/edit" element={<MaterialSaleFormPage />} />

        <Route path="inventory/customer-returns" element={<CustomerReturnsListPage />} />
        <Route path="inventory/customer-returns/new" element={<CustomerReturnFormPage />} />
        <Route path="inventory/customer-returns/:id" element={<CustomerReturnDetailPage />} />
        <Route path="inventory/customer-returns/:id/edit" element={<CustomerReturnFormPage />} />

        <Route path="inventory/import" element={<ImportPage />} />

        <Route path="*" element={<NotFoundPage />} />
      </Route>
    </Routes>
  );
}

function NotFoundPage() {
  return (
    <EmptyState
      icon={FileQuestion}
      title="Sayfa bulunamadı"
      description="Aradığınız adres taşınmış veya hiç var olmamış olabilir."
      action={
        <ButtonLink variant="primary" to="/">
          Genel Bakış'a dön
        </ButtonLink>
      }
    />
  );
}
