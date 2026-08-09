import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import type { PagedResult } from '../api/pagination';
import { renderWithProviders } from '../test/renderWithProviders';
import type { Product } from './productsApi';
import { listProducts } from './productsApi';
import StockDocumentFormPage from './StockDocumentFormPage';
import StockDocumentsListPage from './StockDocumentsListPage';
import {
  createStockDocument,
  listStockDocuments,
  postStockDocument,
  type StockDocument,
} from './stockDocumentsApi';
import type { Warehouse } from './warehousesApi';
import { listWarehouses } from './warehousesApi';

vi.mock('./stockDocumentsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./stockDocumentsApi')>()),
  listStockDocuments: vi.fn(),
  createStockDocument: vi.fn(),
  postStockDocument: vi.fn(),
}));

vi.mock('./productsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./productsApi')>()),
  listProducts: vi.fn(),
}));

vi.mock('./warehousesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./warehousesApi')>()),
  listWarehouses: vi.fn(),
}));

const listStockDocumentsMock = vi.mocked(listStockDocuments);
const createStockDocumentMock = vi.mocked(createStockDocument);
const postStockDocumentMock = vi.mocked(postStockDocument);
const listProductsMock = vi.mocked(listProducts);
const listWarehousesMock = vi.mocked(listWarehouses);

const product: Product = {
  id: '0198f2d0-0000-7000-8000-000000000301',
  code: 'CEM-42',
  name: 'Portland Cement',
  baseUnitOfMeasureId: '0198f2d0-0000-7000-8000-000000000201',
  baseUnitOfMeasureCode: 'KG',
  barcode: null,
  isArchived: false,
  createdAtUtc: '2026-08-02T09:00:00Z',
  updatedAtUtc: '2026-08-02T09:00:00Z',
};

const warehouse: Warehouse = {
  id: '0198f2d0-0000-7000-8000-000000000401',
  code: 'ANA-DEPO',
  name: 'Ana Depo',
  isArchived: false,
  createdAtUtc: '2026-08-02T09:00:00Z',
  updatedAtUtc: '2026-08-02T09:00:00Z',
};

const document: StockDocument = {
  id: '0198f2d0-0000-7000-8000-000000000501',
  documentNumber: 'ADJ-20260802-000000000501',
  type: 'Adjustment',
  documentDate: '2026-08-01',
  reasonCode: 'Correction',
  note: 'Routine correction',
  status: 'Draft',
  createdAtUtc: '2026-08-02T09:00:00Z',
  updatedAtUtc: '2026-08-02T09:00:00Z',
  postedAtUtc: null,
  reversedAtUtc: null,
  lines: [],
};

function page<T>(items: T[]): PagedResult<T> {
  return { items, page: 1, pageSize: 20, totalCount: items.length, totalPages: 1 };
}

describe('Stock document pages', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    listProductsMock.mockResolvedValue(page([product]));
    listWarehousesMock.mockResolvedValue(page([warehouse]));
  });

  it('lists draft adjustments and posts from the row action', async () => {
    const user = userEvent.setup();
    listStockDocumentsMock.mockResolvedValue(page([document]));
    postStockDocumentMock.mockResolvedValue({ ...document, status: 'Posted' });

    renderWithProviders(<StockDocumentsListPage type="Adjustment" />);

    expect(await screen.findByRole('link', { name: document.documentNumber })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Post Et' }));

    await waitFor(() => {
      expect(postStockDocumentMock).toHaveBeenCalledWith('Adjustment', document.id);
    });
  });

  it('creates an opening-stock document with inbound OpeningBalance lines', async () => {
    const user = userEvent.setup();
    createStockDocumentMock.mockResolvedValue({ ...document, type: 'OpeningStock' });

    renderWithProviders(<StockDocumentFormPage type="OpeningStock" />);

    await screen.findByRole('option', { name: `${product.code} - ${product.name}` });
    await user.selectOptions(screen.getByLabelText('Ürün *'), product.id);
    await user.selectOptions(screen.getByLabelText('Depo *'), warehouse.id);
    await user.clear(screen.getByLabelText('Açıklama *'));
    await user.type(screen.getByLabelText('Açıklama *'), 'Initial pilot stock');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(createStockDocumentMock).toHaveBeenCalledWith(
        'OpeningStock',
        expect.objectContaining({
          reasonCode: 'OpeningBalance',
          lines: [expect.objectContaining({ direction: 'In', productId: product.id })],
        }),
      );
    });
  });

  it('creates a negative manual adjustment when the operator selects Cikis', async () => {
    const user = userEvent.setup();
    createStockDocumentMock.mockResolvedValue(document);

    renderWithProviders(<StockDocumentFormPage type="Adjustment" />);

    await screen.findByRole('option', { name: `${product.code} - ${product.name}` });
    await user.selectOptions(screen.getByLabelText('Ürün *'), product.id);
    await user.selectOptions(screen.getByLabelText('Depo *'), warehouse.id);
    await user.selectOptions(screen.getByLabelText('Yön *'), 'Out');
    await user.selectOptions(screen.getByLabelText('Neden *'), 'Loss');
    await user.clear(screen.getByLabelText('Açıklama *'));
    await user.type(screen.getByLabelText('Açıklama *'), 'Broken bags removed');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(createStockDocumentMock).toHaveBeenCalledWith(
        'Adjustment',
        expect.objectContaining({
          reasonCode: 'Loss',
          lines: [expect.objectContaining({ direction: 'Out', warehouseId: warehouse.id })],
        }),
      );
    });
  });
});
