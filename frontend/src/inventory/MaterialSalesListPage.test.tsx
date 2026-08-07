import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { listMaterialSales, postMaterialSale, type MaterialSale } from './materialSalesApi';
import MaterialSalesListPage from './MaterialSalesListPage';
import type { Warehouse } from './warehousesApi';
import { listWarehouses } from './warehousesApi';
import type { Party } from '../parties/partiesApi';
import { listParties } from '../parties/partiesApi';
import { renderWithProviders } from '../test/renderWithProviders';

vi.mock('./materialSalesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./materialSalesApi')>()),
  listMaterialSales: vi.fn(),
  postMaterialSale: vi.fn(),
}));

vi.mock('./warehousesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./warehousesApi')>()),
  listWarehouses: vi.fn(),
}));

vi.mock('../parties/partiesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../parties/partiesApi')>()),
  listParties: vi.fn(),
}));

const listSalesMock = vi.mocked(listMaterialSales);
const postMock = vi.mocked(postMaterialSale);
const listWarehousesMock = vi.mocked(listWarehouses);
const listPartiesMock = vi.mocked(listParties);

const warehouse: Warehouse = {
  id: '0198f2d0-0000-7000-8000-000000003102',
  code: 'ANA-DEPO',
  name: 'Ana Depo',
  isArchived: false,
  createdAtUtc: '2026-08-07T09:00:00Z',
  updatedAtUtc: '2026-08-07T09:00:00Z',
};

const customer: Party = {
  id: '0198f2d0-0000-7000-8000-000000003101',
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

const draftSale: MaterialSale = {
  id: '0198f2d0-0000-7000-8000-000000003103',
  saleNumber: 'SAL-20260807-000000003103',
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
  totalAmount: 500,
  cashAmount: 0,
  creditAmount: 500,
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
};

function page<T>(items: T[]) {
  return { items, page: 1, pageSize: 20, totalCount: items.length, totalPages: 1 };
}

describe('MaterialSalesListPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    listWarehousesMock.mockResolvedValue(page([warehouse]));
    listPartiesMock.mockResolvedValue(page([customer]));
  });

  it('lists draft sales and posts via the row action menu', async () => {
    const user = userEvent.setup();
    listSalesMock.mockResolvedValue(page([draftSale]));
    postMock.mockResolvedValue({ ...draftSale, status: 'Posted' });

    renderWithProviders(<MaterialSalesListPage />);

    expect(await screen.findByRole('link', { name: draftSale.saleNumber })).toBeInTheDocument();
    expect(within(screen.getByRole('table')).getByText(customer.displayName)).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: `${draftSale.saleNumber} işlemleri` }));
    await user.click(screen.getByRole('menuitem', { name: 'Kesinleştir' }));
    await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Satışı Kesinleştir' }));

    await waitFor(() => {
      expect(postMock).toHaveBeenCalledWith(draftSale.id);
    });
  });

  it('shows an empty state instead of an empty table', async () => {
    listSalesMock.mockResolvedValue(page([]));

    renderWithProviders(<MaterialSalesListPage />);

    expect(await screen.findByText('Malzeme satışı bulunamadı')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });
});
