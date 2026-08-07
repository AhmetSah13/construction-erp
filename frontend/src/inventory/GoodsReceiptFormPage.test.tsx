import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import type { Party } from '../parties/partiesApi';
import { listParties } from '../parties/partiesApi';
import { renderWithProviders } from '../test/renderWithProviders';
import GoodsReceiptFormPage from './GoodsReceiptFormPage';
import { createGoodsReceipt } from './goodsReceiptsApi';
import type { Product } from './productsApi';
import { listProducts } from './productsApi';
import type { Warehouse } from './warehousesApi';
import { listWarehouses } from './warehousesApi';

vi.mock('./goodsReceiptsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./goodsReceiptsApi')>()),
  createGoodsReceipt: vi.fn(),
}));

vi.mock('./productsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./productsApi')>()),
  listProducts: vi.fn(),
}));

vi.mock('./warehousesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./warehousesApi')>()),
  listWarehouses: vi.fn(),
}));

vi.mock('../parties/partiesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../parties/partiesApi')>()),
  listParties: vi.fn(),
}));

const createGoodsReceiptMock = vi.mocked(createGoodsReceipt);
const listProductsMock = vi.mocked(listProducts);
const listWarehousesMock = vi.mocked(listWarehouses);
const listPartiesMock = vi.mocked(listParties);

const product: Product = {
  id: '0198f2d0-0000-7000-8000-000000000801',
  code: 'CEM-42',
  name: 'Portland Cement',
  baseUnitOfMeasureId: '0198f2d0-0000-7000-8000-000000000802',
  baseUnitOfMeasureCode: 'KG',
  barcode: null,
  isArchived: false,
  createdAtUtc: '2026-08-02T09:00:00Z',
  updatedAtUtc: '2026-08-02T09:00:00Z',
};

const warehouse: Warehouse = {
  id: '0198f2d0-0000-7000-8000-000000000803',
  code: 'ANA-DEPO',
  name: 'Ana Depo',
  isArchived: false,
  createdAtUtc: '2026-08-02T09:00:00Z',
  updatedAtUtc: '2026-08-02T09:00:00Z',
};

const supplier: Party = {
  id: '0198f2d0-0000-7000-8000-000000000804',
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

function page<T>(items: T[]) {
  return { items, page: 1, pageSize: 500, totalCount: items.length, totalPages: 1 };
}

describe('GoodsReceiptFormPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    listProductsMock.mockResolvedValue(page([product]));
    listWarehousesMock.mockResolvedValue(page([warehouse]));
    listPartiesMock.mockResolvedValue(page([supplier]));
  });

  it('creates a draft goods receipt with a fixed TRY currency and one line', async () => {
    const user = userEvent.setup();
    createGoodsReceiptMock.mockResolvedValue({
      id: '0198f2d0-0000-7000-8000-000000000805',
      receiptNumber: 'GR-20260802-000000000805',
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
      totalAmount: 1_000,
      expenseId: null,
      createdAtUtc: '2026-08-02T09:00:00Z',
      updatedAtUtc: '2026-08-02T09:00:00Z',
      postedAtUtc: null,
      reversedAtUtc: null,
      lines: [],
    });

    renderWithProviders(<GoodsReceiptFormPage />);

    await screen.findByRole('option', { name: `${product.code} - ${product.name}` });
    await user.selectOptions(screen.getByLabelText('Tedarikçi *'), supplier.id);
    await user.selectOptions(screen.getByLabelText('Depo *'), warehouse.id);
    await user.selectOptions(screen.getByLabelText('Ürün *'), product.id);
    await user.clear(screen.getByLabelText('Miktar *'));
    await user.type(screen.getByLabelText('Miktar *'), '10');
    await user.clear(screen.getByLabelText('Birim Fiyat *'));
    await user.type(screen.getByLabelText('Birim Fiyat *'), '100');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(createGoodsReceiptMock).toHaveBeenCalledWith(
        expect.objectContaining({
          supplierPartyId: supplier.id,
          warehouseId: warehouse.id,
          currency: 'TRY',
          lines: [expect.objectContaining({ productId: product.id, quantity: 10, unitPrice: 100 })],
        }),
      );
    });
  });
});
