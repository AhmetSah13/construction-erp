import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { renderWithProviders } from '../test/renderWithProviders';
import { getGoodsReceipt, listGoodsReceipts, type GoodsReceipt } from './goodsReceiptsApi';
import { createSupplierReturn } from './supplierReturnsApi';
import SupplierReturnFormPage from './SupplierReturnFormPage';

vi.mock('./goodsReceiptsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./goodsReceiptsApi')>()),
  listGoodsReceipts: vi.fn(),
  getGoodsReceipt: vi.fn(),
}));

vi.mock('./supplierReturnsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./supplierReturnsApi')>()),
  createSupplierReturn: vi.fn(),
}));

const listGoodsReceiptsMock = vi.mocked(listGoodsReceipts);
const getGoodsReceiptMock = vi.mocked(getGoodsReceipt);
const createSupplierReturnMock = vi.mocked(createSupplierReturn);

const receiptId = '0198f2d0-0000-7000-8000-000000000901';
const lineId = '0198f2d0-0000-7000-8000-000000000902';

const postedReceipt: GoodsReceipt = {
  id: receiptId,
  receiptNumber: 'GR-20260801-000000000901',
  supplierPartyId: '0198f2d0-0000-7000-8000-000000000903',
  supplierDisplayName: 'Anadolu Yapı',
  warehouseId: '0198f2d0-0000-7000-8000-000000000904',
  warehouseCode: 'ANA-DEPO',
  warehouseName: 'Ana Depo',
  receiptDate: '2026-08-01',
  currency: 'TRY',
  externalInvoiceNumber: null,
  externalDispatchNumber: null,
  externalOrderReference: null,
  note: null,
  status: 'Posted',
  totalAmount: 10_000,
  expenseId: '0198f2d0-0000-7000-8000-000000000905',
  createdAtUtc: '2026-08-01T09:00:00Z',
  updatedAtUtc: '2026-08-01T09:00:00Z',
  postedAtUtc: '2026-08-01T10:00:00Z',
  reversedAtUtc: null,
  lines: [
    {
      id: lineId,
      productId: '0198f2d0-0000-7000-8000-000000000906',
      productCode: 'CEM-42',
      productName: 'Portland Cement',
      unitOfMeasureId: '0198f2d0-0000-7000-8000-000000000907',
      unitOfMeasureCode: 'KG',
      quantityScale: 6,
      quantity: 100,
      unitPrice: 100,
      lineTotal: 10_000,
      alreadyReturnedQuantity: 60,
      remainingReturnableQuantity: 40,
    },
  ],
};

function page<T>(items: T[]) {
  return { items, page: 1, pageSize: 200, totalCount: items.length, totalPages: 1 };
}

describe('SupplierReturnFormPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    listGoodsReceiptsMock.mockResolvedValue(page([postedReceipt]));
    getGoodsReceiptMock.mockResolvedValue(postedReceipt);
  });

  it('shows the authoritative remaining returnable quantity once a receipt is selected', async () => {
    const user = userEvent.setup();

    renderWithProviders(<SupplierReturnFormPage />);

    await screen.findByRole('option', { name: new RegExp(postedReceipt.receiptNumber) });
    await user.selectOptions(screen.getByLabelText('Mal Girişi *'), receiptId);

    expect(
      await screen.findByRole('option', { name: /CEM-42 - Portland Cement · Kalan: 40 KG/ }),
    ).toBeInTheDocument();

    await user.selectOptions(screen.getByLabelText('Mal Girişi Satırı *'), lineId);

    expect(await screen.findByText(/Kalan iade edilebilir miktar: 40 KG/)).toBeInTheDocument();
  });

  it('submits only goodsReceiptLineId and quantity per line — product and price are never sent', async () => {
    const user = userEvent.setup();
    createSupplierReturnMock.mockResolvedValue({
      id: '0198f2d0-0000-7000-8000-000000000908',
      returnNumber: 'SR-20260802-000000000908',
      goodsReceiptId: receiptId,
      goodsReceiptNumber: postedReceipt.receiptNumber,
      supplierPartyId: postedReceipt.supplierPartyId,
      supplierDisplayName: postedReceipt.supplierDisplayName,
      warehouseId: postedReceipt.warehouseId,
      warehouseCode: postedReceipt.warehouseCode,
      warehouseName: postedReceipt.warehouseName,
      returnDate: '2026-08-02',
      currency: 'TRY',
      externalReference: null,
      note: null,
      status: 'Draft',
      totalAmount: 1_500,
      createdAtUtc: '2026-08-02T09:00:00Z',
      updatedAtUtc: '2026-08-02T09:00:00Z',
      postedAtUtc: null,
      reversedAtUtc: null,
      lines: [],
    });

    renderWithProviders(<SupplierReturnFormPage />);

    await screen.findByRole('option', { name: new RegExp(postedReceipt.receiptNumber) });
    await user.selectOptions(screen.getByLabelText('Mal Girişi *'), receiptId);
    await user.selectOptions(await screen.findByLabelText('Mal Girişi Satırı *'), lineId);
    await user.type(screen.getByLabelText('Miktar *'), '15');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(createSupplierReturnMock).toHaveBeenCalledWith({
        goodsReceiptId: receiptId,
        returnDate: expect.any(String),
        externalReference: null,
        note: null,
        lines: [{ goodsReceiptLineId: lineId, quantity: 15 }],
      });
    });
  });

  it('disables Kaydet until a receipt is selected', async () => {
    renderWithProviders(<SupplierReturnFormPage />);

    await screen.findByLabelText('Mal Girişi *');
    expect(screen.queryByRole('button', { name: 'Kaydet' })).not.toBeInTheDocument();
    expect(screen.getByText('Satırları düzenlemek için önce bir mal girişi seçin.')).toBeInTheDocument();
  });
});
