import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { renderWithProviders } from '../test/renderWithProviders';
import ProductFormPage from './ProductFormPage';
import { createProduct, getProduct, updateProduct, type Product } from './productsApi';
import { listUnitsOfMeasure, type UnitOfMeasure } from './unitsOfMeasureApi';

vi.mock('./productsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./productsApi')>()),
  createProduct: vi.fn(),
  updateProduct: vi.fn(),
  getProduct: vi.fn(),
}));

vi.mock('./unitsOfMeasureApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./unitsOfMeasureApi')>()),
  listUnitsOfMeasure: vi.fn(),
}));

const createProductMock = vi.mocked(createProduct);
const updateProductMock = vi.mocked(updateProduct);
const getProductMock = vi.mocked(getProduct);
const listUnitsOfMeasureMock = vi.mocked(listUnitsOfMeasure);

const kg: UnitOfMeasure = {
  id: '0198f2d0-0000-7000-8000-000000000201',
  code: 'KG',
  name: 'Kilogram',
  quantityScale: 3,
  isArchived: false,
  createdAtUtc: '2026-08-02T09:00:00Z',
  updatedAtUtc: '2026-08-02T09:00:00Z',
};

const adet: UnitOfMeasure = {
  id: '0198f2d0-0000-7000-8000-000000000202',
  code: 'AD',
  name: 'Adet',
  quantityScale: 0,
  isArchived: false,
  createdAtUtc: '2026-08-02T09:00:00Z',
  updatedAtUtc: '2026-08-02T09:00:00Z',
};

const created: Product = {
  id: '0198f2d0-0000-7000-8000-000000000301',
  code: 'CEM-42',
  name: 'Portland Çimento',
  baseUnitOfMeasureId: kg.id,
  baseUnitOfMeasureCode: 'KG',
  barcode: null,
  isArchived: false,
  createdAtUtc: '2026-08-02T09:00:00Z',
  updatedAtUtc: '2026-08-02T09:00:00Z',
};

function unitsPage(items: UnitOfMeasure[]) {
  return { items, page: 1, pageSize: 200, totalCount: items.length, totalPages: 1 };
}

describe('ProductFormPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    listUnitsOfMeasureMock.mockResolvedValue(unitsPage([kg, adet]));
  });

  it('refuses to submit without a code, a name or a base unit', async () => {
    const user = userEvent.setup();

    renderWithProviders(<ProductFormPage />, { route: '/inventory/products/new' });

    expect(screen.getByRole('heading', { name: 'Yeni Ürün' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByText('Ürün kodu zorunludur.')).toBeInTheDocument();
    expect(screen.getByText('Ürün adı zorunludur.')).toBeInTheDocument();
    expect(screen.getByText('Bir ölçü birimi seçmelisiniz.')).toBeInTheDocument();
    expect(createProductMock).not.toHaveBeenCalled();
  });

  it('lists active units of measure as base-unit choices', async () => {
    renderWithProviders(<ProductFormPage />, { route: '/inventory/products/new' });

    await waitFor(() => {
      expect(listUnitsOfMeasureMock).toHaveBeenCalledWith(
        expect.objectContaining({ includeArchived: false }),
      );
    });

    expect(await screen.findByRole('option', { name: 'KG · Kilogram' })).toBeInTheDocument();
    expect(screen.getByRole('option', { name: 'AD · Adet' })).toBeInTheDocument();
  });

  it('creates the product with the selected base unit and no barcode', async () => {
    const user = userEvent.setup();

    createProductMock.mockResolvedValue(created);

    renderWithProviders(<ProductFormPage />, { route: '/inventory/products/new' });

    await user.type(screen.getByLabelText(/Ürün Kodu/), 'CEM-42');
    await user.type(screen.getByLabelText(/Ürün Adı/), 'Portland Çimento');
    await screen.findByRole('option', { name: 'KG · Kilogram' });
    await user.selectOptions(screen.getByLabelText(/Temel Ölçü Birimi/), kg.id);

    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(createProductMock).toHaveBeenCalledWith({
        code: 'CEM-42',
        name: 'Portland Çimento',
        baseUnitOfMeasureId: kg.id,
        barcode: null,
      });
    });

    expect(await screen.findByTestId('navigated')).toBeInTheDocument();
  });

  it('sends a trimmed, optional barcode', async () => {
    const user = userEvent.setup();

    createProductMock.mockResolvedValue({ ...created, barcode: '1234567890' });

    renderWithProviders(<ProductFormPage />, { route: '/inventory/products/new' });

    await user.type(screen.getByLabelText(/Ürün Kodu/), 'CEM-42');
    await user.type(screen.getByLabelText(/Ürün Adı/), 'Portland Çimento');
    await screen.findByRole('option', { name: 'KG · Kilogram' });
    await user.selectOptions(screen.getByLabelText(/Temel Ölçü Birimi/), kg.id);
    await user.type(screen.getByLabelText('Barkod'), '  1234567890  ');

    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(createProductMock).toHaveBeenCalledWith(
        expect.objectContaining({ barcode: '1234567890' }),
      );
    });
  });

  it('loads an existing product for edit and preselects its base unit', async () => {
    const user = userEvent.setup();

    getProductMock.mockResolvedValue(created);
    updateProductMock.mockResolvedValue({ ...created, baseUnitOfMeasureId: adet.id });

    renderWithProviders(<ProductFormPage />, {
      route: `/inventory/products/${created.id}/edit`,
      path: '/inventory/products/:id/edit',
    });

    expect(await screen.findByRole('heading', { name: 'Ürünü Düzenle' })).toBeInTheDocument();
    expect(screen.getByLabelText(/Ürün Kodu/)).toHaveValue('CEM-42');
    expect(screen.getByLabelText(/Temel Ölçü Birimi/)).toHaveValue(kg.id);

    await user.selectOptions(screen.getByLabelText(/Temel Ölçü Birimi/), adet.id);
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(updateProductMock).toHaveBeenCalledWith(
        created.id,
        expect.objectContaining({ baseUnitOfMeasureId: adet.id }),
      );
    });
  });

  it('keeps an archived base unit selectable when a saved product still references it', async () => {
    const archivedUnitId = '0198f2d0-0000-7000-8000-000000000299';

    // The active-units query never returns the archived unit; only the product
    // being edited still points at it.
    getProductMock.mockResolvedValue({
      ...created,
      baseUnitOfMeasureId: archivedUnitId,
      baseUnitOfMeasureCode: 'LT',
    });

    renderWithProviders(<ProductFormPage />, {
      route: `/inventory/products/${created.id}/edit`,
      path: '/inventory/products/:id/edit',
    });

    expect(await screen.findByRole('option', { name: 'LT (arşivli)' })).toBeInTheDocument();
    expect(screen.getByLabelText(/Temel Ölçü Birimi/)).toHaveValue(archivedUnitId);
  });

  it('surfaces a failure to load the units of measure', async () => {
    listUnitsOfMeasureMock.mockRejectedValue(new ApiError(500, 'Units unavailable.'));

    renderWithProviders(<ProductFormPage />, { route: '/inventory/products/new' });

    expect(await screen.findByText('Ölçü birimleri yüklenemedi.')).toBeInTheDocument();
  });

  it('shows the problem the server reported and clears it on the next submit attempt', async () => {
    const user = userEvent.setup();

    createProductMock.mockRejectedValueOnce(
      new ApiError(409, "Another product already uses the code 'CEM-42'."),
    );

    renderWithProviders(<ProductFormPage />, { route: '/inventory/products/new' });

    await user.type(screen.getByLabelText(/Ürün Kodu/), 'CEM-42');
    await user.type(screen.getByLabelText(/Ürün Adı/), 'Portland Çimento');
    await screen.findByRole('option', { name: 'KG · Kilogram' });
    await user.selectOptions(screen.getByLabelText(/Temel Ölçü Birimi/), kg.id);
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByRole('alert')).toHaveTextContent(
      "Another product already uses the code 'CEM-42'.",
    );

    createProductMock.mockResolvedValueOnce(created);
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(
        screen.queryByText("Another product already uses the code 'CEM-42'."),
      ).not.toBeInTheDocument();
    });

    expect(await screen.findByTestId('navigated')).toBeInTheDocument();
  });

  it('shows a field-level problem the server reported for the base unit', async () => {
    const user = userEvent.setup();

    createProductMock.mockRejectedValue(
      new ApiError(400, 'One or more validation errors occurred.', {
        baseUnitOfMeasureId: ['The selected base unit of measure is archived.'],
      }),
    );

    renderWithProviders(<ProductFormPage />, { route: '/inventory/products/new' });

    await user.type(screen.getByLabelText(/Ürün Kodu/), 'CEM-42');
    await user.type(screen.getByLabelText(/Ürün Adı/), 'Portland Çimento');
    await screen.findByRole('option', { name: 'KG · Kilogram' });
    await user.selectOptions(screen.getByLabelText(/Temel Ölçü Birimi/), kg.id);
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'The selected base unit of measure is archived.',
    );
  });

  it('blocks editing when the product is archived', async () => {
    getProductMock.mockResolvedValue({ ...created, isArchived: true });

    renderWithProviders(<ProductFormPage />, {
      route: `/inventory/products/${created.id}/edit`,
      path: '/inventory/products/:id/edit',
    });

    expect(
      await screen.findByText('Bu ürün arşivlendiği için artık düzenlenemez.'),
    ).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Kaydet' })).not.toBeInTheDocument();
  });
});
