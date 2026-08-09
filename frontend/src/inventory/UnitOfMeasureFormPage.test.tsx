import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { renderWithProviders } from '../test/renderWithProviders';
import UnitOfMeasureFormPage from './UnitOfMeasureFormPage';
import {
  createUnitOfMeasure,
  getUnitOfMeasure,
  updateUnitOfMeasure,
  type UnitOfMeasure,
} from './unitsOfMeasureApi';

vi.mock('./unitsOfMeasureApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./unitsOfMeasureApi')>()),
  createUnitOfMeasure: vi.fn(),
  updateUnitOfMeasure: vi.fn(),
  getUnitOfMeasure: vi.fn(),
}));

const createUnitOfMeasureMock = vi.mocked(createUnitOfMeasure);
const updateUnitOfMeasureMock = vi.mocked(updateUnitOfMeasure);
const getUnitOfMeasureMock = vi.mocked(getUnitOfMeasure);

const created: UnitOfMeasure = {
  id: '0198f2d0-0000-7000-8000-000000000201',
  code: 'KG',
  name: 'Kilogram',
  quantityScale: 3,
  isArchived: false,
  createdAtUtc: '2026-08-02T09:00:00Z',
  updatedAtUtc: '2026-08-02T09:00:00Z',
};

describe('UnitOfMeasureFormPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it('refuses to submit without a code and a name', async () => {
    const user = userEvent.setup();

    renderWithProviders(<UnitOfMeasureFormPage />, { route: '/inventory/units-of-measure/new' });

    expect(screen.getByRole('heading', { name: 'Yeni Birim' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByText('Birim kodu zorunludur.')).toBeInTheDocument();
    expect(screen.getByText('Birim adı zorunludur.')).toBeInTheDocument();
    expect(createUnitOfMeasureMock).not.toHaveBeenCalled();
  });

  it('creates the unit and navigates away on success', async () => {
    const user = userEvent.setup();

    createUnitOfMeasureMock.mockResolvedValue(created);

    renderWithProviders(<UnitOfMeasureFormPage />, { route: '/inventory/units-of-measure/new' });

    await user.type(screen.getByLabelText(/Birim Kodu/), 'KG');
    await user.type(screen.getByLabelText(/Birim Adı/), 'Kilogram');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(createUnitOfMeasureMock).toHaveBeenCalledWith({
        code: 'KG',
        name: 'Kilogram',
        quantityScale: 6,
      });
    });

    expect(await screen.findByTestId('navigated')).toBeInTheDocument();
  });

  it('loads an existing unit for edit and saves updates', async () => {
    const user = userEvent.setup();

    getUnitOfMeasureMock.mockResolvedValue(created);
    updateUnitOfMeasureMock.mockResolvedValue({ ...created, name: 'Kilogram (güncel)' });

    renderWithProviders(<UnitOfMeasureFormPage />, {
      route: `/inventory/units-of-measure/${created.id}/edit`,
      path: '/inventory/units-of-measure/:id/edit',
    });

    expect(await screen.findByRole('heading', { name: 'Birimi Düzenle' })).toBeInTheDocument();
    expect(screen.getByLabelText(/Birim Kodu/)).toHaveValue('KG');
    expect(screen.getByLabelText(/Miktar Hassasiyeti/)).toHaveValue(3);

    await user.clear(screen.getByLabelText(/Birim Adı/));
    await user.type(screen.getByLabelText(/Birim Adı/), 'Kilogram (güncel)');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(updateUnitOfMeasureMock).toHaveBeenCalledWith(
        created.id,
        expect.objectContaining({ name: 'Kilogram (güncel)' }),
      );
    });
  });

  it('shows the problem the server reported', async () => {
    const user = userEvent.setup();

    createUnitOfMeasureMock.mockRejectedValue(
      new ApiError(409, "Another unit of measure already uses the code 'KG'."),
    );

    renderWithProviders(<UnitOfMeasureFormPage />, { route: '/inventory/units-of-measure/new' });

    await user.type(screen.getByLabelText(/Birim Kodu/), 'KG');
    await user.type(screen.getByLabelText(/Birim Adı/), 'Kilogram');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByRole('alert')).toHaveTextContent(
      "Another unit of measure already uses the code 'KG'.",
    );
  });

  it('blocks editing when the unit is archived', async () => {
    getUnitOfMeasureMock.mockResolvedValue({ ...created, isArchived: true });

    renderWithProviders(<UnitOfMeasureFormPage />, {
      route: `/inventory/units-of-measure/${created.id}/edit`,
      path: '/inventory/units-of-measure/:id/edit',
    });

    expect(
      await screen.findByText('Bu ölçü birimi arşivlendiği için artık düzenlenemez.'),
    ).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Kaydet' })).not.toBeInTheDocument();
  });
});
