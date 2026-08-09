import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import type { Party } from '../parties/partiesApi';
import { listParties } from '../parties/partiesApi';
import { renderWithProviders } from '../test/renderWithProviders';
import {
  listGoodsReceipts,
  postGoodsReceipt,
  type GoodsReceipt,
} from './goodsReceiptsApi';
import GoodsReceiptsListPage from './GoodsReceiptsListPage';
import type { Warehouse } from './warehousesApi';
import { listWarehouses } from './warehousesApi';

vi.mock('./goodsReceiptsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./goodsReceiptsApi')>()),
  listGoodsReceipts: vi.fn(),
  postGoodsReceipt: vi.fn(),
}));

vi.mock('./warehousesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./warehousesApi')>()),
  listWarehouses: vi.fn(),
}));

vi.mock('../parties/partiesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../parties/partiesApi')>()),
  listParties: vi.fn(),
}));

const listGoodsReceiptsMock = vi.mocked(listGoodsReceipts);
const postMock = vi.mocked(postGoodsReceipt);
const listWarehousesMock = vi.mocked(listWarehouses);
const listPartiesMock = vi.mocked(listParties);

const supplier: Party = {
  id: '0198f2d0-0000-7000-8000-000000001101',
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
  id: '0198f2d0-0000-7000-8000-000000001102',
  code: 'ANA-DEPO',
  name: 'Ana Depo',
  isArchived: false,
  createdAtUtc: '2026-08-02T09:00:00Z',
  updatedAtUtc: '2026-08-02T09:00:00Z',
};

const draftReceipt: GoodsReceipt = {
  id: '0198f2d0-0000-7000-8000-000000001103',
  receiptNumber: 'GR-20260802-000000001103',
  supplierPartyId: supplier.id,
  supplierDisplayName: supplier.displayName,
  warehouseId: warehouse.id,
  warehouseCode: warehouse.code,
  warehouseName: warehouse.name,
  receiptDate: '2026-08-02',
  currency: 'TRY',
  externalInvoiceNumber: null,
  externalDispatchNumber: null,
  externalOrderReference: null,
  note: null,
  status: 'Draft',
  totalAmount: 5_000,
  expenseId: null,
  createdAtUtc: '2026-08-02T09:00:00Z',
  updatedAtUtc: '2026-08-02T09:00:00Z',
  postedAtUtc: null,
  reversedAtUtc: null,
  lines: [],
};

function page<T>(items: T[]) {
  return { items, page: 1, pageSize: 20, totalCount: items.length, totalPages: 1 };
}

describe('GoodsReceiptsListPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    listWarehousesMock.mockResolvedValue(page([warehouse]));
    listPartiesMock.mockResolvedValue(page([supplier]));
  });

  it('lists draft receipts and posts one via the row action menu', async () => {
    const user = userEvent.setup();
    listGoodsReceiptsMock.mockResolvedValue(page([draftReceipt]));
    postMock.mockResolvedValue({ ...draftReceipt, status: 'Posted' });

    renderWithProviders(<GoodsReceiptsListPage />);

    expect(await screen.findByRole('link', { name: draftReceipt.receiptNumber })).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: `${draftReceipt.receiptNumber} işlemleri` }));
    await user.click(screen.getByRole('menuitem', { name: 'Kesinleştir' }));
    await user.click(
      within(screen.getByRole('alertdialog')).getByRole('button', {
        name: 'Mal Girişini Kesinleştir',
      }),
    );

    await waitFor(() => {
      expect(postMock).toHaveBeenCalledWith(draftReceipt.id);
    });
  });

  it('shows an empty state with a create action when nothing matches', async () => {
    listGoodsReceiptsMock.mockResolvedValue(page([]));

    renderWithProviders(<GoodsReceiptsListPage />);

    expect(await screen.findByText('Mal girişi bulunamadı')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });
});
