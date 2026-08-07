import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { getExpenseSettlementSummary, type ExpenseSettlementSummary } from '../finance/expensesApi';
import { renderWithProviders } from '../test/renderWithProviders';
import GoodsReceiptDetailPage from './GoodsReceiptDetailPage';
import {
  getGoodsReceipt,
  postGoodsReceipt,
  reverseGoodsReceipt,
  type GoodsReceipt,
} from './goodsReceiptsApi';
import { listSupplierReturns, type SupplierReturn } from './supplierReturnsApi';

vi.mock('./goodsReceiptsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./goodsReceiptsApi')>()),
  getGoodsReceipt: vi.fn(),
  postGoodsReceipt: vi.fn(),
  reverseGoodsReceipt: vi.fn(),
}));

vi.mock('./supplierReturnsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./supplierReturnsApi')>()),
  listSupplierReturns: vi.fn(),
}));

vi.mock('../finance/expensesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../finance/expensesApi')>()),
  getExpenseSettlementSummary: vi.fn(),
}));

const getGoodsReceiptMock = vi.mocked(getGoodsReceipt);
const postMock = vi.mocked(postGoodsReceipt);
const reverseMock = vi.mocked(reverseGoodsReceipt);
const listSupplierReturnsMock = vi.mocked(listSupplierReturns);
const settlementMock = vi.mocked(getExpenseSettlementSummary);

const receiptId = '0198f2d0-0000-7000-8000-000000000601';
const expenseId = '0198f2d0-0000-7000-8000-000000000602';

const draftReceipt: GoodsReceipt = {
  id: receiptId,
  receiptNumber: 'GR-20260801-000000000601',
  supplierPartyId: '0198f2d0-0000-7000-8000-000000000603',
  supplierDisplayName: 'Anadolu Yapı',
  warehouseId: '0198f2d0-0000-7000-8000-000000000604',
  warehouseCode: 'ANA-DEPO',
  warehouseName: 'Ana Depo',
  receiptDate: '2026-08-01',
  currency: 'TRY',
  externalInvoiceNumber: null,
  externalDispatchNumber: null,
  externalOrderReference: null,
  note: null,
  status: 'Draft',
  totalAmount: 10_000,
  expenseId: null,
  createdAtUtc: '2026-08-01T09:00:00Z',
  updatedAtUtc: '2026-08-01T09:00:00Z',
  postedAtUtc: null,
  reversedAtUtc: null,
  lines: [
    {
      id: '0198f2d0-0000-7000-8000-000000000605',
      productId: '0198f2d0-0000-7000-8000-000000000606',
      productCode: 'CEM-42',
      productName: 'Portland Cement',
      unitOfMeasureId: '0198f2d0-0000-7000-8000-000000000607',
      unitOfMeasureCode: 'KG',
      quantityScale: 6,
      quantity: 100,
      unitPrice: 100,
      lineTotal: 10_000,
      alreadyReturnedQuantity: 0,
      remainingReturnableQuantity: 0,
    },
  ],
};

const postedReceipt: GoodsReceipt = {
  ...draftReceipt,
  status: 'Posted',
  postedAtUtc: '2026-08-01T10:00:00Z',
  expenseId,
  lines: [{ ...draftReceipt.lines[0]!, remainingReturnableQuantity: 40 }],
};

const settlement: ExpenseSettlementSummary = {
  expenseId,
  expenseAmount: 10_000,
  postedPaymentAmount: 2_000,
  supplierReturnCreditAmount: 1_500,
  remainingAmount: 6_500,
  isFullySettled: false,
  currency: 'TRY',
};

function emptyReturns() {
  return { items: [] as SupplierReturn[], page: 1, pageSize: 50, totalCount: 0, totalPages: 0 };
}

describe('GoodsReceiptDetailPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    listSupplierReturnsMock.mockResolvedValue(emptyReturns());
  });

  it('shows Edit and Post for a draft receipt, not Reverse', async () => {
    getGoodsReceiptMock.mockResolvedValue(draftReceipt);

    renderWithProviders(<GoodsReceiptDetailPage />, {
      route: `/inventory/goods-receipts/${receiptId}`,
      path: '/inventory/goods-receipts/:id',
    });

    expect(await screen.findByText('Mal Girişi Detayı')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Düzenle' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Kesinleştir' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Ters Çevir' })).not.toBeInTheDocument();
    // Remaining returnable is zero while unposted lines carry no advisory value.
    expect(screen.getAllByText('0 KG').length).toBeGreaterThan(0);
  });

  it('posts a draft receipt after confirmation', async () => {
    const user = userEvent.setup();
    getGoodsReceiptMock.mockResolvedValue(draftReceipt);
    postMock.mockResolvedValue(postedReceipt);

    renderWithProviders(<GoodsReceiptDetailPage />, {
      route: `/inventory/goods-receipts/${receiptId}`,
      path: '/inventory/goods-receipts/:id',
    });

    await user.click(await screen.findByRole('button', { name: 'Kesinleştir' }));
    expect(postMock).not.toHaveBeenCalled();

    await user.click(
      within(screen.getByRole('alertdialog')).getByRole('button', {
        name: 'Mal Girişini Kesinleştir',
      }),
    );

    await waitFor(() => {
      expect(postMock).toHaveBeenCalledWith(receiptId);
    });
  });

  it('shows Reverse (not Edit) for a posted receipt and renders the settlement summary from the server', async () => {
    getGoodsReceiptMock.mockResolvedValue(postedReceipt);
    settlementMock.mockResolvedValue(settlement);

    renderWithProviders(<GoodsReceiptDetailPage />, {
      route: `/inventory/goods-receipts/${receiptId}`,
      path: '/inventory/goods-receipts/:id',
    });

    expect(await screen.findByRole('button', { name: 'Ters Çevir' })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Düzenle' })).not.toBeInTheDocument();

    expect(await screen.findByRole('heading', { name: 'Ödeme Özeti' })).toBeInTheDocument();
    expect(screen.getByText('İade Kredisi')).toBeInTheDocument();
    expect(screen.getByText('₺1.500,00')).toBeInTheDocument();
    expect(screen.getByText('₺6.500,00')).toBeInTheDocument();
    // The remaining-returnable line advisory value is displayed as sent by the API.
    expect(screen.getByText('40 KG')).toBeInTheDocument();
  });

  it('reverses a posted receipt and surfaces a server conflict in the dialog', async () => {
    const user = userEvent.setup();
    getGoodsReceiptMock.mockResolvedValue(postedReceipt);
    settlementMock.mockResolvedValue(settlement);
    reverseMock.mockRejectedValue(
      new ApiError(409, 'Bu mal girişi için açık bir tedarikçi iadesi var.'),
    );

    renderWithProviders(<GoodsReceiptDetailPage />, {
      route: `/inventory/goods-receipts/${receiptId}`,
      path: '/inventory/goods-receipts/:id',
    });

    await user.click(await screen.findByRole('button', { name: 'Ters Çevir' }));
    const dialog = screen.getByRole('alertdialog');
    await user.click(within(dialog).getByRole('button', { name: 'Ters Çevir' }));

    expect(
      await within(dialog).findByText('Bu mal girişi için açık bir tedarikçi iadesi var.'),
    ).toBeInTheDocument();
  });

  it('lists related supplier returns for the receipt', async () => {
    getGoodsReceiptMock.mockResolvedValue(postedReceipt);
    settlementMock.mockResolvedValue(settlement);
    listSupplierReturnsMock.mockResolvedValue({
      items: [
        {
          id: '0198f2d0-0000-7000-8000-000000000701',
          returnNumber: 'SR-20260802-000000000701',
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
          status: 'Posted',
          totalAmount: 1_500,
          createdAtUtc: '2026-08-02T09:00:00Z',
          updatedAtUtc: '2026-08-02T09:00:00Z',
          postedAtUtc: '2026-08-02T09:00:00Z',
          reversedAtUtc: null,
          lines: [],
        },
      ],
      page: 1,
      pageSize: 50,
      totalCount: 1,
      totalPages: 1,
    });

    renderWithProviders(<GoodsReceiptDetailPage />, {
      route: `/inventory/goods-receipts/${receiptId}`,
      path: '/inventory/goods-receipts/:id',
    });

    expect(
      await screen.findByRole('link', { name: 'SR-20260802-000000000701' }),
    ).toHaveAttribute('href', '/inventory/supplier-returns/0198f2d0-0000-7000-8000-000000000701');
  });
});
