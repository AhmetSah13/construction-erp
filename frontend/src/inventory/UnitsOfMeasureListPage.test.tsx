import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import type { PagedResult } from '../api/pagination';
import { renderWithProviders } from '../test/renderWithProviders';
import UnitsOfMeasureListPage from './UnitsOfMeasureListPage';
import {
  archiveUnitOfMeasure,
  listUnitsOfMeasure,
  restoreUnitOfMeasure,
  type UnitOfMeasure,
} from './unitsOfMeasureApi';

vi.mock('./unitsOfMeasureApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./unitsOfMeasureApi')>()),
  listUnitsOfMeasure: vi.fn(),
  archiveUnitOfMeasure: vi.fn(),
  restoreUnitOfMeasure: vi.fn(),
}));

const listUnitsOfMeasureMock = vi.mocked(listUnitsOfMeasure);
const archiveUnitOfMeasureMock = vi.mocked(archiveUnitOfMeasure);
const restoreUnitOfMeasureMock = vi.mocked(restoreUnitOfMeasure);

const kg: UnitOfMeasure = {
  id: '0198f2d0-0000-7000-8000-000000000201',
  code: 'KG',
  name: 'Kilogram',
  quantityScale: 3,
  isArchived: false,
  createdAtUtc: '2026-08-02T09:00:00Z',
  updatedAtUtc: '2026-08-02T09:00:00Z',
};

function page(items: UnitOfMeasure[], totalCount = items.length): PagedResult<UnitOfMeasure> {
  return { items, page: 1, pageSize: 20, totalCount, totalPages: 1 };
}

async function openRowMenu(user: ReturnType<typeof userEvent.setup>, code: string): Promise<void> {
  await user.click(screen.getByRole('button', { name: `${code} işlemleri` }));
}

describe('UnitsOfMeasureListPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it('shows Turkish list chrome and the units the API returned', async () => {
    listUnitsOfMeasureMock.mockResolvedValue(page([kg]));

    renderWithProviders(<UnitsOfMeasureListPage />);

    expect(await screen.findByRole('heading', { name: 'Ölçü Birimleri' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Yeni Birim' })).toBeInTheDocument();
    expect(await screen.findByRole('link', { name: 'KG' })).toBeInTheDocument();
    expect(screen.getByText('Kilogram')).toBeInTheDocument();
    expect(screen.getAllByText('Aktif').length).toBeGreaterThan(0);
  });

  it('shows a loading skeleton while the list is pending', () => {
    listUnitsOfMeasureMock.mockReturnValue(new Promise(() => undefined));

    renderWithProviders(<UnitsOfMeasureListPage />);

    expect(screen.getByRole('status')).toHaveTextContent('Ölçü birimleri yükleniyor…');
  });

  it('shows an empty state instead of an empty table', async () => {
    listUnitsOfMeasureMock.mockResolvedValue(page([]));

    renderWithProviders(<UnitsOfMeasureListPage />);

    expect(await screen.findByText('Birim bulunamadı')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('reports a failed request', async () => {
    listUnitsOfMeasureMock.mockRejectedValue(new ApiError(500, 'Something went wrong.'));

    renderWithProviders(<UnitsOfMeasureListPage />);

    expect(await screen.findByRole('alert')).toHaveTextContent('Something went wrong.');
  });

  it('passes the search term and archive filter to the API', async () => {
    const user = userEvent.setup();

    listUnitsOfMeasureMock.mockResolvedValue(page([kg]));

    renderWithProviders(<UnitsOfMeasureListPage />);

    await screen.findByRole('link', { name: 'KG' });

    await user.type(screen.getByLabelText('Ara'), 'kg');
    await user.click(screen.getByLabelText('Arşivlenenleri Göster'));

    await waitFor(() => {
      expect(listUnitsOfMeasureMock).toHaveBeenLastCalledWith(
        expect.objectContaining({ search: 'kg', includeArchived: true, page: 1 }),
      );
    });
  });

  it('archives a unit from the action menu only after confirmation', async () => {
    const user = userEvent.setup();

    listUnitsOfMeasureMock.mockResolvedValue(page([kg]));
    archiveUnitOfMeasureMock.mockResolvedValue({ ...kg, isArchived: true });

    renderWithProviders(<UnitsOfMeasureListPage />);

    await screen.findByRole('link', { name: 'KG' });
    await openRowMenu(user, 'KG');
    await user.click(screen.getByRole('menuitem', { name: 'Arşivle' }));

    expect(archiveUnitOfMeasureMock).not.toHaveBeenCalled();
    expect(screen.getByText(/Bu ölçü birimi arşivlenecek/)).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Arşivle' }));

    await waitFor(() => {
      expect(archiveUnitOfMeasureMock.mock.calls[0]?.[0]).toBe(kg.id);
    });
  });

  it('reports a failed archive without hiding the row', async () => {
    const user = userEvent.setup();

    listUnitsOfMeasureMock.mockResolvedValue(page([kg]));
    archiveUnitOfMeasureMock.mockRejectedValue(new ApiError(409, 'This unit is already archived.'));

    renderWithProviders(<UnitsOfMeasureListPage />);

    await screen.findByRole('link', { name: 'KG' });
    await openRowMenu(user, 'KG');
    await user.click(screen.getByRole('menuitem', { name: 'Arşivle' }));
    await user.click(screen.getByRole('button', { name: 'Arşivle' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('This unit is already archived.');
    expect(screen.getByRole('link', { name: 'KG' })).toBeInTheDocument();
  });

  it('offers restore instead of archive for an archived unit', async () => {
    const user = userEvent.setup();

    listUnitsOfMeasureMock.mockResolvedValue(page([{ ...kg, isArchived: true }]));
    restoreUnitOfMeasureMock.mockResolvedValue(kg);

    renderWithProviders(<UnitsOfMeasureListPage />);

    const row = (await screen.findByRole('link', { name: 'KG' })).closest('tr')!;

    expect(within(row).getAllByText('Arşivlendi').length).toBeGreaterThan(0);
    await openRowMenu(user, 'KG');
    expect(screen.queryByRole('menuitem', { name: 'Arşivle' })).not.toBeInTheDocument();
    expect(screen.getByRole('menuitem', { name: 'Geri Yükle' })).toBeInTheDocument();

    await user.click(screen.getByRole('menuitem', { name: 'Geri Yükle' }));
    await user.click(screen.getByRole('button', { name: 'Geri Yükle' }));

    await waitFor(() => {
      expect(restoreUnitOfMeasureMock.mock.calls[0]?.[0]).toBe(kg.id);
    });
  });
});
