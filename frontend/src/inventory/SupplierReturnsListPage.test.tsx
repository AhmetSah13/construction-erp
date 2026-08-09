import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import type { Party } from '../parties/partiesApi';
import { listParties } from '../parties/partiesApi';
import { renderWithProviders } from '../test/renderWithProviders';
import type { Warehouse } from './warehousesApi';
import { listWarehouses } from './warehousesApi';
import {
  listSupplierReturns,
  postSupplierReturn,
  type SupplierReturn,
} from './supplierReturnsApi';
import SupplierReturnsListPage from './SupplierReturnsListPage';

vi.mock('./supplierReturnsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./supplierReturnsApi')>()),
  listSupplierReturns: vi.fn(),
  postSupplierReturn: vi.fn(),
}));

vi.mock('./warehousesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./warehousesApi')>()),
  listWarehouses: vi.fn(),
}));

vi.mock('../parties/partiesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../parties/partiesApi')>()),
  listParties: vi.fn(),
}));

const listSupplierReturnsMock = vi.mocked(listSupplierReturns);
const postMock = vi.mocked(postSupplierReturn);
const listWarehousesMock = vi.mocked(listWarehouses);
const listPartiesMock = vi.mocked(listParties);

const supplier: Party = {
  id: '0198f2d0-0000-7000-8000-000000001201',
  displayName: 'Anadolu Yapı',
  kind: 'Organization',
  roles: ['Supplier'],
  taxNumber: null,
  taxOffice: null,
  email: null,
  phone: null,
  address: null,
  isArchived: false,
  createdAtUtc: '2026-08-02T09:00:00Z',
  updatedAtUtc: '2026-08-02T09:00:00Z',
};

const warehouse: Warehouse = {
  id: '0198f2d0-0000-7000-8000-000000001202',
  code: 'ANA-DEPO',
  name: 'Ana Depo',
  isArchived: false,
  createdAtUtc: '2026-08-02T09:00:00Z',
  updatedAtUtc: '2026-08-02T09:00:00Z',
};

const draftReturn: SupplierReturn = {
  id: '0198f2d0-0000-7000-8000-000000001203',
  returnNumber: 'SR-20260802-000000001203',
  goodsReceiptId: '0198f2d0-0000-7000-8000-000000001204',
  goodsReceiptNumber: 'GR-20260801-000000001204',
  supplierPartyId: supplier.id,
  supplierDisplayName: supplier.displayName,
  warehouseId: warehouse.id,
  warehouseCode: warehouse.code,
  warehouseName: warehouse.name,
  returnDate: '2026-08-02',
  currency: 'TRY',
  externalReference: null,
  note: null,
  status: 'Draft',
  totalAmount: 1_500,
  createdAtUtc: '2026-08-02T09:00:00Z',
  updatedAtUtc: '2026-08-02T09:00:00Z',
  postedAtUtc: null,
  reversedAtUtc: null,
  lines: [],
};

function page<T>(items: T[]) {
  return { items, page: 1, pageSize: 20, totalCount: items.length, totalPages: 1 };
}

describe('SupplierReturnsListPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    listWarehousesMock.mockResolvedValue(page([warehouse]));
    listPartiesMock.mockResolvedValue(page([supplier]));
  });

  it('lists draft returns, links to the source receipt and posts via the row action menu', async () => {
    const user = userEvent.setup();
    listSupplierReturnsMock.mockResolvedValue(page([draftReturn]));
    postMock.mockResolvedValue({ ...draftReturn, status: 'Posted' });

    renderWithProviders(<SupplierReturnsListPage />);

    expect(await screen.findByRole('link', { name: draftReturn.returnNumber })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: draftReturn.goodsReceiptNumber })).toHaveAttribute(
      'href',
      `/inventory/goods-receipts/${draftReturn.goodsReceiptId}`,
    );

    await user.click(screen.getByRole('button', { name: `${draftReturn.returnNumber} işlemleri` }));
    await user.click(screen.getByRole('menuitem', { name: 'Kesinleştir' }));
    await user.click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'İadeyi Kesinleştir' }),
    );

    await waitFor(() => {
      expect(postMock).toHaveBeenCalledWith(draftReturn.id);
    });
  });

  it('shows an empty state instead of an empty table', async () => {
    listSupplierReturnsMock.mockResolvedValue(page([]));

    renderWithProviders(<SupplierReturnsListPage />);

    expect(await screen.findByText('Tedarikçi iadesi bulunamadı')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });
});
