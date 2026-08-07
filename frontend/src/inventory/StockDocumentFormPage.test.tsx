import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { renderWithProviders } from '../test/renderWithProviders';
import type { Product } from './productsApi';
import { listProducts } from './productsApi';
import StockDocumentFormPage from './StockDocumentFormPage';
import { createStockDocument, type StockDocument } from './stockDocumentsApi';
import type { Warehouse } from './warehousesApi';
import { listWarehouses } from './warehousesApi';

vi.mock('./stockDocumentsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./stockDocumentsApi')>()),
  createStockDocument: vi.fn(),
}));

vi.mock('./productsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./productsApi')>()),
  listProducts: vi.fn(),
}));

vi.mock('./warehousesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./warehousesApi')>()),
  listWarehouses: vi.fn(),
}));

const createStockDocumentMock = vi.mocked(createStockDocument);
const listProductsMock = vi.mocked(listProducts);
const listWarehousesMock = vi.mocked(listWarehouses);

const product: Product = {
  id: '0198f2d0-0000-7000-8000-000000000901',
  code: 'CEM-42',
  name: 'Portland Çimento',
  baseUnitOfMeasureId: '0198f2d0-0000-7000-8000-000000000902',
  baseUnitOfMeasureCode: 'KG',
  barcode: null,
  isArchived: false,
  createdAtUtc: '2026-08-07T09:00:00Z',
  updatedAtUtc: '2026-08-07T09:00:00Z',
};

const warehouse: Warehouse = {
  id: '0198f2d0-0000-7000-8000-000000000903',
  code: 'ANA-DEPO',
  name: 'Ana Depo',
  isArchived: false,
  createdAtUtc: '2026-08-07T09:00:00Z',
  updatedAtUtc: '2026-08-07T09:00:00Z',
};

const saved: StockDocument = {
  id: '0198f2d0-0000-7000-8000-000000000904',
  documentNumber: 'OPN-20260807-000000000904',
  type: 'OpeningStock',
  documentDate: '2026-08-07',
  reasonCode: 'OpeningBalance',
  note: 'Açılış',
  status: 'Draft',
  createdAtUtc: '2026-08-07T09:00:00Z',
  updatedAtUtc: '2026-08-07T09:00:00Z',
  postedAtUtc: null,
  reversedAtUtc: null,
  lines: [],
};

function page<T>(items: T[]) {
  return { items, page: 1, pageSize: 500, totalCount: items.length, totalPages: 1 };
}

describe('StockDocumentFormPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    listProductsMock.mockResolvedValue(page([product]));
    listWarehousesMock.mockResolvedValue(page([warehouse]));
    createStockDocumentMock.mockResolvedValue(saved);
  });

  it('sends the operator-entered unit cost on an opening stock line', async () => {
    const user = userEvent.setup();
    renderWithProviders(<StockDocumentFormPage type="OpeningStock" />);

    await screen.findByRole('option', { name: `${product.code} - ${product.name}` });
    await user.selectOptions(screen.getByLabelText('Ürün *'), product.id);
    await user.selectOptions(screen.getByLabelText('Depo *'), warehouse.id);
    await user.clear(screen.getByLabelText('Miktar *'));
    await user.type(screen.getByLabelText('Miktar *'), '10');
    await user.type(screen.getByLabelText('Birim Maliyet *'), '25.5');
    await user.type(screen.getByLabelText('Açıklama *'), 'Açılış');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(createStockDocumentMock).toHaveBeenCalledWith(
        'OpeningStock',
        expect.objectContaining({
          lines: [
            expect.objectContaining({
              productId: product.id,
              warehouseId: warehouse.id,
              quantity: 10,
              direction: 'In',
              unitCost: 25.5,
            }),
          ],
        }),
      );
    });
  });

  it('sends no unit cost for an outbound adjustment line, which consumes the warehouse average', async () => {
    const user = userEvent.setup();
    renderWithProviders(<StockDocumentFormPage type="Adjustment" />);

    await screen.findByRole('option', { name: `${product.code} - ${product.name}` });
    await user.selectOptions(screen.getByLabelText('Ürün *'), product.id);
    await user.selectOptions(screen.getByLabelText('Depo *'), warehouse.id);
    await user.selectOptions(screen.getByLabelText('Yön *'), 'Out');
    await user.type(screen.getByLabelText('Açıklama *'), 'Hasar düzeltmesi');

    // The cost field is not offered at all for an outbound line: there is nothing for the
    // operator to state, because the value comes from the pair's own average.
    expect(screen.queryByLabelText('Birim Maliyet')).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(createStockDocumentMock).toHaveBeenCalledWith(
        'Adjustment',
        expect.objectContaining({
          lines: [expect.objectContaining({ direction: 'Out', unitCost: null })],
        }),
      );
    });
  });

  it('leaves the unit cost absent rather than zero when an adjustment line omits it', async () => {
    const user = userEvent.setup();
    renderWithProviders(<StockDocumentFormPage type="Adjustment" />);

    await screen.findByRole('option', { name: `${product.code} - ${product.name}` });
    await user.selectOptions(screen.getByLabelText('Ürün *'), product.id);
    await user.selectOptions(screen.getByLabelText('Depo *'), warehouse.id);
    await user.type(screen.getByLabelText('Açıklama *'), 'Bulunan stok');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(createStockDocumentMock).toHaveBeenCalledWith(
        'Adjustment',
        expect.objectContaining({
          lines: [expect.objectContaining({ direction: 'In', unitCost: null })],
        }),
      );
    });
  });
});
