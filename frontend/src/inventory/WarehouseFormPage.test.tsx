import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { renderWithProviders } from '../test/renderWithProviders';
import WarehouseFormPage from './WarehouseFormPage';
import { createWarehouse, getWarehouse, updateWarehouse, type Warehouse } from './warehousesApi';

vi.mock('./warehousesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./warehousesApi')>()),
  createWarehouse: vi.fn(),
  updateWarehouse: vi.fn(),
  getWarehouse: vi.fn(),
}));

const createWarehouseMock = vi.mocked(createWarehouse);
const updateWarehouseMock = vi.mocked(updateWarehouse);
const getWarehouseMock = vi.mocked(getWarehouse);

const created: Warehouse = {
  id: '0198f2d0-0000-7000-8000-000000000101',
  code: 'ANA-DEPO',
  name: 'Ana Depo',
  isArchived: false,
  createdAtUtc: '2026-08-02T09:00:00Z',
  updatedAtUtc: '2026-08-02T09:00:00Z',
};

describe('WarehouseFormPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it('refuses to submit without a code and a name', async () => {
    const user = userEvent.setup();

    renderWithProviders(<WarehouseFormPage />, { route: '/inventory/warehouses/new' });

    expect(screen.getByRole('heading', { name: 'Yeni Depo' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByText('Depo kodu zorunludur.')).toBeInTheDocument();
    expect(screen.getByText('Depo adı zorunludur.')).toBeInTheDocument();
    expect(createWarehouseMock).not.toHaveBeenCalled();
  });

  it('creates the warehouse and navigates away on success', async () => {
    const user = userEvent.setup();

    createWarehouseMock.mockResolvedValue(created);

    renderWithProviders(<WarehouseFormPage />, { route: '/inventory/warehouses/new' });

    await user.type(screen.getByLabelText(/Depo Kodu/), 'ANA-DEPO');
    await user.type(screen.getByLabelText(/Depo Adı/), 'Ana Depo');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(createWarehouseMock).toHaveBeenCalledWith({ code: 'ANA-DEPO', name: 'Ana Depo' });
    });

    expect(await screen.findByTestId('navigated')).toBeInTheDocument();
  });

  it('loads an existing warehouse for edit and saves updates', async () => {
    const user = userEvent.setup();

    getWarehouseMock.mockResolvedValue(created);
    updateWarehouseMock.mockResolvedValue({ ...created, name: 'Merkez Depo' });

    renderWithProviders(<WarehouseFormPage />, {
      route: `/inventory/warehouses/${created.id}/edit`,
      path: '/inventory/warehouses/:id/edit',
    });

    expect(await screen.findByRole('heading', { name: 'Depoyu Düzenle' })).toBeInTheDocument();
    expect(screen.getByLabelText(/Depo Kodu/)).toHaveValue('ANA-DEPO');

    await user.clear(screen.getByLabelText(/Depo Adı/));
    await user.type(screen.getByLabelText(/Depo Adı/), 'Merkez Depo');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(updateWarehouseMock).toHaveBeenCalledWith(
        created.id,
        expect.objectContaining({ name: 'Merkez Depo' }),
      );
    });
  });

  it('shows the problem the server reported and clears it on the next submit', async () => {
    const user = userEvent.setup();

    createWarehouseMock.mockRejectedValueOnce(
      new ApiError(409, "Another warehouse already uses the code 'ANA-DEPO'."),
    );

    renderWithProviders(<WarehouseFormPage />, { route: '/inventory/warehouses/new' });

    await user.type(screen.getByLabelText(/Depo Kodu/), 'ANA-DEPO');
    await user.type(screen.getByLabelText(/Depo Adı/), 'Ana Depo');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByRole('alert')).toHaveTextContent(
      "Another warehouse already uses the code 'ANA-DEPO'.",
    );

    // A stale error from a previous failed attempt must not linger once a new submit begins.
    createWarehouseMock.mockResolvedValueOnce(created);
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(
        screen.queryByText("Another warehouse already uses the code 'ANA-DEPO'."),
      ).not.toBeInTheDocument();
    });
  });

  it('blocks editing when the warehouse is archived', async () => {
    getWarehouseMock.mockResolvedValue({ ...created, isArchived: true });

    renderWithProviders(<WarehouseFormPage />, {
      route: `/inventory/warehouses/${created.id}/edit`,
      path: '/inventory/warehouses/:id/edit',
    });

    expect(
      await screen.findByText('Bu depo arşivlendiği için artık düzenlenemez.'),
    ).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Kaydet' })).not.toBeInTheDocument();
  });
});
