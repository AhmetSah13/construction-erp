import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import type { PagedResult } from '../api/pagination';
import { renderWithProviders } from '../test/renderWithProviders';
import WarehousesListPage from './WarehousesListPage';
import {
  archiveWarehouse,
  listWarehouses,
  restoreWarehouse,
  type Warehouse,
} from './warehousesApi';

vi.mock('./warehousesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./warehousesApi')>()),
  listWarehouses: vi.fn(),
  archiveWarehouse: vi.fn(),
  restoreWarehouse: vi.fn(),
}));

const listWarehousesMock = vi.mocked(listWarehouses);
const archiveWarehouseMock = vi.mocked(archiveWarehouse);
const restoreWarehouseMock = vi.mocked(restoreWarehouse);

const anaDepo: Warehouse = {
  id: '0198f2d0-0000-7000-8000-000000000101',
  code: 'ANA-DEPO',
  name: 'Ana Depo',
  isArchived: false,
  createdAtUtc: '2026-08-02T09:00:00Z',
  updatedAtUtc: '2026-08-02T09:00:00Z',
};

function page(items: Warehouse[], totalCount = items.length): PagedResult<Warehouse> {
  return { items, page: 1, pageSize: 20, totalCount, totalPages: 1 };
}

async function openRowMenu(user: ReturnType<typeof userEvent.setup>, code: string): Promise<void> {
  await user.click(screen.getByRole('button', { name: `${code} işlemleri` }));
}

describe('WarehousesListPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it('shows Turkish list chrome and the warehouses the API returned', async () => {
    listWarehousesMock.mockResolvedValue(page([anaDepo]));

    renderWithProviders(<WarehousesListPage />);

    expect(await screen.findByRole('heading', { name: 'Depolar' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Yeni Depo' })).toBeInTheDocument();
    expect(await screen.findByRole('link', { name: 'ANA-DEPO' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Depo Kodu' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Depo Adı' })).toBeInTheDocument();
    expect(screen.getByText('Ana Depo')).toBeInTheDocument();
    expect(screen.getAllByText('Aktif').length).toBeGreaterThan(0);
  });

  it('shows a loading skeleton while the list is pending', () => {
    listWarehousesMock.mockReturnValue(new Promise(() => undefined));

    renderWithProviders(<WarehousesListPage />);

    expect(screen.getByRole('status')).toHaveTextContent('Depolar yükleniyor…');
  });

  it('shows an empty state instead of an empty table', async () => {
    listWarehousesMock.mockResolvedValue(page([]));

    renderWithProviders(<WarehousesListPage />);

    expect(await screen.findByText('Depo bulunamadı')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('reports a failed request', async () => {
    listWarehousesMock.mockRejectedValue(new ApiError(500, 'Something went wrong.'));

    renderWithProviders(<WarehousesListPage />);

    expect(await screen.findByRole('alert')).toHaveTextContent('Something went wrong.');
  });

  it('passes the search term and archive filter to the API', async () => {
    const user = userEvent.setup();

    listWarehousesMock.mockResolvedValue(page([anaDepo]));

    renderWithProviders(<WarehousesListPage />);

    await screen.findByRole('link', { name: 'ANA-DEPO' });

    await user.type(screen.getByLabelText('Ara'), 'ana');
    await user.click(screen.getByLabelText('Arşivlenenleri Göster'));

    await waitFor(() => {
      expect(listWarehousesMock).toHaveBeenLastCalledWith(
        expect.objectContaining({ search: 'ana', includeArchived: true, page: 1 }),
      );
    });
  });

  it('archives a warehouse from the action menu only after confirmation', async () => {
    const user = userEvent.setup();

    listWarehousesMock.mockResolvedValue(page([anaDepo]));
    archiveWarehouseMock.mockResolvedValue({ ...anaDepo, isArchived: true });

    renderWithProviders(<WarehousesListPage />);

    await screen.findByRole('link', { name: 'ANA-DEPO' });
    await openRowMenu(user, 'ANA-DEPO');
    await user.click(screen.getByRole('menuitem', { name: 'Arşivle' }));

    expect(archiveWarehouseMock).not.toHaveBeenCalled();
    expect(screen.getByText(/Bu depo arşivlenecek/)).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Arşivle' }));

    await waitFor(() => {
      expect(archiveWarehouseMock.mock.calls[0]?.[0]).toBe(anaDepo.id);
    });
  });

  it('leaves the warehouse alone when the archive action is cancelled', async () => {
    const user = userEvent.setup();

    listWarehousesMock.mockResolvedValue(page([anaDepo]));

    renderWithProviders(<WarehousesListPage />);

    await screen.findByRole('link', { name: 'ANA-DEPO' });
    await openRowMenu(user, 'ANA-DEPO');
    await user.click(screen.getByRole('menuitem', { name: 'Arşivle' }));
    await user.click(screen.getByRole('button', { name: 'İptal' }));

    expect(archiveWarehouseMock).not.toHaveBeenCalled();
  });

  it('reports a failed archive without hiding the row', async () => {
    const user = userEvent.setup();

    listWarehousesMock.mockResolvedValue(page([anaDepo]));
    archiveWarehouseMock.mockRejectedValue(
      new ApiError(409, 'This warehouse is already archived.'),
    );

    renderWithProviders(<WarehousesListPage />);

    await screen.findByRole('link', { name: 'ANA-DEPO' });
    await openRowMenu(user, 'ANA-DEPO');
    await user.click(screen.getByRole('menuitem', { name: 'Arşivle' }));
    await user.click(screen.getByRole('button', { name: 'Arşivle' }));

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'This warehouse is already archived.',
    );
    expect(screen.getByRole('link', { name: 'ANA-DEPO' })).toBeInTheDocument();
  });

  it('offers restore instead of archive for an archived warehouse', async () => {
    const user = userEvent.setup();

    listWarehousesMock.mockResolvedValue(page([{ ...anaDepo, isArchived: true }]));
    restoreWarehouseMock.mockResolvedValue(anaDepo);

    renderWithProviders(<WarehousesListPage />);

    const row = (await screen.findByRole('link', { name: 'ANA-DEPO' })).closest('tr')!;

    expect(within(row).getAllByText('Arşivlendi').length).toBeGreaterThan(0);
    await openRowMenu(user, 'ANA-DEPO');
    expect(screen.queryByRole('menuitem', { name: 'Arşivle' })).not.toBeInTheDocument();
    expect(screen.queryByRole('menuitem', { name: 'Düzenle' })).not.toBeInTheDocument();
    expect(screen.getByRole('menuitem', { name: 'Geri Yükle' })).toBeInTheDocument();

    await user.click(screen.getByRole('menuitem', { name: 'Geri Yükle' }));
    await user.click(screen.getByRole('button', { name: 'Geri Yükle' }));

    await waitFor(() => {
      expect(restoreWarehouseMock.mock.calls[0]?.[0]).toBe(anaDepo.id);
    });
  });
});
