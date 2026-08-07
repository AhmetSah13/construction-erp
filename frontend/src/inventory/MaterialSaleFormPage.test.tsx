import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { listFinancialAccounts, type FinancialAccount } from '../finance/financialAccountsApi';
import type { Party } from '../parties/partiesApi';
import { listParties } from '../parties/partiesApi';
import { listProjects } from '../projects/projectsApi';
import { renderWithProviders } from '../test/renderWithProviders';
import { createMaterialSale } from './materialSalesApi';
import MaterialSaleFormPage from './MaterialSaleFormPage';
import type { Product } from './productsApi';
import { listProducts } from './productsApi';
import type { Warehouse } from './warehousesApi';
import { listWarehouses } from './warehousesApi';

vi.mock('./productsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./productsApi')>()),
  listProducts: vi.fn(),
}));

vi.mock('./warehousesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./warehousesApi')>()),
  listWarehouses: vi.fn(),
}));

vi.mock('../projects/projectsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../projects/projectsApi')>()),
  listProjects: vi.fn(),
}));

vi.mock('../parties/partiesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../parties/partiesApi')>()),
  listParties: vi.fn(),
}));

vi.mock('../finance/financialAccountsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../finance/financialAccountsApi')>()),
  listFinancialAccounts: vi.fn(),
}));

vi.mock('./materialSalesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./materialSalesApi')>()),
  createMaterialSale: vi.fn(),
}));

const listProductsMock = vi.mocked(listProducts);
const listWarehousesMock = vi.mocked(listWarehouses);
const listProjectsMock = vi.mocked(listProjects);
const listPartiesMock = vi.mocked(listParties);
const listAccountsMock = vi.mocked(listFinancialAccounts);
const createSaleMock = vi.mocked(createMaterialSale);

const customer: Party = {
  id: '0198f2d0-0000-7000-8000-000000007201',
  displayName: 'ABC İnşaat',
  kind: 'Organization',
  roles: ['Customer'],
  taxNumber: null,
  taxOffice: null,
  email: null,
  phone: null,
  address: null,
  isArchived: false,
  createdAtUtc: '2026-08-07T09:00:00Z',
  updatedAtUtc: '2026-08-07T09:00:00Z',
};

const warehouse: Warehouse = {
  id: '0198f2d0-0000-7000-8000-000000007202',
  code: 'ANA-DEPO',
  name: 'Ana Depo',
  isArchived: false,
  createdAtUtc: '2026-08-07T09:00:00Z',
  updatedAtUtc: '2026-08-07T09:00:00Z',
};

const product: Product = {
  id: '0198f2d0-0000-7000-8000-000000007203',
  code: 'CEM-42',
  name: 'Portland Cement',
  baseUnitOfMeasureId: '0198f2d0-0000-7000-8000-000000007204',
  baseUnitOfMeasureCode: 'KG',
  barcode: null,
  isArchived: false,
  createdAtUtc: '2026-08-07T09:00:00Z',
  updatedAtUtc: '2026-08-07T09:00:00Z',
};

const account: FinancialAccount = {
  id: '0198f2d0-0000-7000-8000-000000007205',
  code: 'BANK-01',
  name: 'Ziraat',
  type: 'Bank',
  currency: 'TRY',
  isArchived: false,
  createdAtUtc: '2026-08-07T09:00:00Z',
  updatedAtUtc: '2026-08-07T09:00:00Z',
};

function page<T>(items: T[]) {
  return { items, page: 1, pageSize: 500, totalCount: items.length, totalPages: 1 };
}

describe('MaterialSaleFormPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    listPartiesMock.mockResolvedValue(page([customer]));
    listProjectsMock.mockResolvedValue(page([]));
    listWarehousesMock.mockResolvedValue(page([warehouse]));
    listProductsMock.mockResolvedValue(page([product]));
    listAccountsMock.mockResolvedValue(page([account]));
  });

  it('submits a credit sale with a product/quantity/price line and no financial account', async () => {
    const user = userEvent.setup();
    createSaleMock.mockResolvedValue({
      id: '0198f2d0-0000-7000-8000-000000007206',
      saleNumber: 'SAL-20260807-000000007206',
      customerPartyId: customer.id,
      customerName: customer.displayName,
      projectId: null,
      projectCode: null,
      projectName: null,
      warehouseId: warehouse.id,
      warehouseCode: warehouse.code,
      warehouseName: warehouse.name,
      saleDate: '2026-08-07',
      externalReference: null,
      note: null,
      status: 'Draft',
      totalAmount: 250,
      cashAmount: 0,
      creditAmount: 250,
      financialAccountId: null,
      financialAccountName: null,
      totalCost: 0,
      customerReceivableId: null,
      customerCollectionId: null,
      createdAtUtc: '2026-08-07T09:00:00Z',
      updatedAtUtc: '2026-08-07T09:00:00Z',
      postedAtUtc: null,
      reversedAtUtc: null,
      lines: [],
    });

    renderWithProviders(<MaterialSaleFormPage />);

    expect(await screen.findByRole('option', { name: customer.displayName })).toBeInTheDocument();
    await user.selectOptions(screen.getByLabelText('Müşteri *'), customer.id);
    await user.selectOptions(screen.getByLabelText('Depo *'), warehouse.id);
    await user.selectOptions(screen.getByLabelText('Ürün *'), product.id);
    await user.clear(screen.getByLabelText('Miktar *'));
    await user.type(screen.getByLabelText('Miktar *'), '5');
    await user.type(screen.getByLabelText('Birim Fiyat *'), '50');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(createSaleMock).toHaveBeenCalledWith({
        customerPartyId: customer.id,
        projectId: null,
        warehouseId: warehouse.id,
        saleDate: expect.any(String),
        externalReference: null,
        note: null,
        cashAmount: 0,
        financialAccountId: null,
        lines: [{ productId: product.id, quantity: 5, unitPrice: 50 }],
      });
    });
  });

  it('requires a financial account once a cash amount is entered', async () => {
    const user = userEvent.setup();

    renderWithProviders(<MaterialSaleFormPage />);

    await screen.findByRole('option', { name: customer.displayName });
    expect(screen.queryByLabelText('Tahsilat Hesabı *')).not.toBeInTheDocument();

    await user.clear(screen.getByLabelText('Nakit Tutar *'));
    await user.type(screen.getByLabelText('Nakit Tutar *'), '100');

    expect(await screen.findByLabelText('Tahsilat Hesabı *')).toBeInTheDocument();
  });
});
