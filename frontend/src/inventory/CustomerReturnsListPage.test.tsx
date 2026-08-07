import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { listCustomerReturns, postCustomerReturn, type CustomerReturn } from './customerReturnsApi';
import CustomerReturnsListPage from './CustomerReturnsListPage';
import type { Warehouse } from './warehousesApi';
import { listWarehouses } from './warehousesApi';
import { renderWithProviders } from '../test/renderWithProviders';

vi.mock('./customerReturnsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./customerReturnsApi')>()),
  listCustomerReturns: vi.fn(),
  postCustomerReturn: vi.fn(),
}));

vi.mock('./warehousesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./warehousesApi')>()),
  listWarehouses: vi.fn(),
}));

const listReturnsMock = vi.mocked(listCustomerReturns);
const postMock = vi.mocked(postCustomerReturn);
const listWarehousesMock = vi.mocked(listWarehouses);

const warehouse: Warehouse = {
  id: '0198f2d0-0000-7000-8000-000000004102',
  code: 'ANA-DEPO',
  name: 'Ana Depo',
  isArchived: false,
  createdAtUtc: '2026-08-07T09:00:00Z',
  updatedAtUtc: '2026-08-07T09:00:00Z',
};

const draftReturn: CustomerReturn = {
  id: '0198f2d0-0000-7000-8000-000000004103',
  returnNumber: 'CRT-20260807-000000004103',
  materialSaleId: '0198f2d0-0000-7000-8000-000000004199',
  saleNumber: 'SAL-20260807-000000004199',
  customerPartyId: '0198f2d0-0000-7000-8000-000000004101',
  customerName: 'ABC İnşaat',
  warehouseId: warehouse.id,
  warehouseCode: warehouse.code,
  warehouseName: warehouse.name,
  returnDate: '2026-08-08',
  note: null,
  status: 'Draft',
  creditedTotal: 0,
  creditedCostTotal: 0,
  createdAtUtc: '2026-08-08T09:00:00Z',
  updatedAtUtc: '2026-08-08T09:00:00Z',
  postedAtUtc: null,
  reversedAtUtc: null,
  lines: [],
};

function page<T>(items: T[]) {
  return { items, page: 1, pageSize: 20, totalCount: items.length, totalPages: 1 };
}

describe('CustomerReturnsListPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    listWarehousesMock.mockResolvedValue(page([warehouse]));
  });

  it('lists draft returns, links to the source sale and posts via the row action menu', async () => {
    const user = userEvent.setup();
    listReturnsMock.mockResolvedValue(page([draftReturn]));
    postMock.mockResolvedValue({ ...draftReturn, status: 'Posted' });

    renderWithProviders(<CustomerReturnsListPage />);

    expect(await screen.findByRole('link', { name: draftReturn.returnNumber })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: draftReturn.saleNumber })).toHaveAttribute(
      'href',
      `/inventory/material-sales/${draftReturn.materialSaleId}`,
    );

    await user.click(screen.getByRole('button', { name: `${draftReturn.returnNumber} işlemleri` }));
    await user.click(screen.getByRole('menuitem', { name: 'Kesinleştir' }));
    await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'İadeyi Kesinleştir' }));

    await waitFor(() => {
      expect(postMock).toHaveBeenCalledWith(draftReturn.id);
    });
  });

  it('shows an empty state instead of an empty table', async () => {
    listReturnsMock.mockResolvedValue(page([]));

    renderWithProviders(<CustomerReturnsListPage />);

    expect(await screen.findByText('Müşteri iadesi bulunamadı')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });
});
