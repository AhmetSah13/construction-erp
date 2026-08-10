import { screen, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { listSupplierPayments, type SupplierPayment } from '../finance/supplierPaymentsApi';
import { listGoodsReceipts, type GoodsReceipt } from '../inventory/goodsReceiptsApi';
import { listSupplierReturns, type SupplierReturn } from '../inventory/supplierReturnsApi';
import { renderWithProviders } from '../test/renderWithProviders';
import PurchasingWorkspacePage from './PurchasingWorkspacePage';

vi.mock('../inventory/goodsReceiptsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../inventory/goodsReceiptsApi')>()),
  listGoodsReceipts: vi.fn(),
}));
vi.mock('../inventory/supplierReturnsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../inventory/supplierReturnsApi')>()),
  listSupplierReturns: vi.fn(),
}));
vi.mock('../finance/supplierPaymentsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../finance/supplierPaymentsApi')>()),
  listSupplierPayments: vi.fn(),
}));

const receipt: GoodsReceipt = {
  id: '0198f2d0-0000-7000-8000-0000000006a1',
  receiptNumber: 'GRN-20260810-000000000001',
  supplierPartyId: '0198f2d0-0000-7000-8000-0000000006a2',
  supplierDisplayName: 'Akçay Yapı Malzemeleri',
  warehouseId: '0198f2d0-0000-7000-8000-0000000006a3',
  warehouseCode: 'ANA-DEPO',
  warehouseName: 'Ana Depo',
  receiptDate: '2026-08-10',
  currency: 'TRY',
  externalInvoiceNumber: null,
  externalDispatchNumber: null,
  externalOrderReference: null,
  note: null,
  status: 'Posted',
  totalAmount: 129_500,
  expenseId: '0198f2d0-0000-7000-8000-0000000006a4',
  createdAtUtc: '2026-08-10T09:00:00Z',
  updatedAtUtc: '2026-08-10T09:00:00Z',
  postedAtUtc: '2026-08-10T09:00:00Z',
  reversedAtUtc: null,
  lines: [],
};

const payment: SupplierPayment = {
  id: '0198f2d0-0000-7000-8000-0000000006b1',
  paymentNumber: 'PAY-20260810-000000000001',
  expenseId: receipt.expenseId,
  expenseNumber: 'EXP-20260810-000000000001',
  supplierOpeningEntryId: null,
  supplierOpeningNumber: null,
  supplierPartyId: receipt.supplierPartyId,
  supplierDisplayName: 'Akçay Yapı Malzemeleri',
  financialAccountId: '0198f2d0-0000-7000-8000-0000000006b2',
  financialAccountCode: 'KASA-01',
  paymentDate: '2026-08-10',
  description: null,
  amount: 80_000,
  currency: 'TRY',
  status: 'Posted',
  reversalOfPaymentId: null,
  createdAtUtc: '2026-08-10T10:00:00Z',
  updatedAtUtc: '2026-08-10T10:00:00Z',
  postedAtUtc: '2026-08-10T10:00:00Z',
  reversedAtUtc: null,
};

const supplierReturn: SupplierReturn = {
  id: '0198f2d0-0000-7000-8000-0000000006c1',
  returnNumber: 'SRT-20260810-000000000001',
  goodsReceiptId: receipt.id,
  goodsReceiptNumber: receipt.receiptNumber,
  supplierPartyId: receipt.supplierPartyId,
  supplierDisplayName: 'Akçay Yapı Malzemeleri',
  warehouseId: receipt.warehouseId,
  warehouseCode: 'ANA-DEPO',
  warehouseName: 'Ana Depo',
  returnDate: '2026-08-11',
  currency: 'TRY',
  externalReference: null,
  note: null,
  status: 'Draft',
  totalAmount: 400,
  createdAtUtc: '2026-08-11T09:00:00Z',
  updatedAtUtc: '2026-08-11T09:00:00Z',
  postedAtUtc: null,
  reversedAtUtc: null,
  lines: [],
};

function page<T>(items: readonly T[], totalCount = items.length) {
  return { items: [...items], page: 1, pageSize: 5, totalCount, totalPages: 1 };
}

/** Distinguishes the count query (`pageSize: 1`) from the recent-activity one. */
function isDraftCountCall(params: { readonly pageSize?: number }): boolean {
  return params.pageSize === 1;
}

describe('PurchasingWorkspacePage', () => {
  beforeEach(() => {
    vi.resetAllMocks();

    vi.mocked(listGoodsReceipts).mockImplementation((params) =>
      Promise.resolve(isDraftCountCall(params) ? page<GoodsReceipt>([], 2) : page([receipt])),
    );
    vi.mocked(listSupplierPayments).mockImplementation((params) =>
      Promise.resolve(isDraftCountCall(params) ? page<SupplierPayment>([], 0) : page([payment])),
    );
    vi.mocked(listSupplierReturns).mockImplementation((params) =>
      Promise.resolve(
        isDraftCountCall(params) ? page<SupplierReturn>([], 1) : page([supplierReturn]),
      ),
    );
  });

  it('opens on the work rather than on a document table', async () => {
    renderWithProviders(<PurchasingWorkspacePage />, { route: '/purchasing' });

    expect(screen.getByRole('heading', { level: 2, name: 'Satın Alma' })).toBeInTheDocument();

    // The two things purchasing actually does, with one accented button.
    const start = screen.getByRole('link', { name: /Mal Girişi Kaydet/ });
    expect(start).toHaveAttribute('href', '/inventory/goods-receipts/new');
    expect(screen.getByRole('link', { name: 'Ödeme Kaydet' })).toHaveAttribute(
      'href',
      '/payments/new',
    );

    // The relationship between the four steps, in plain Turkish.
    expect(await screen.findByText('Tedarikçiye borç')).toBeInTheDocument();
  });

  /**
   * Every figure is a `totalCount` the server computed for a filter this page
   * then links to, so the tile and the list behind it cannot disagree.
   */
  it('counts only unfinished work, and links each count to the list that holds it', async () => {
    renderWithProviders(<PurchasingWorkspacePage />, { route: '/purchasing' });

    const receipts = await screen.findByRole('link', {
      name: /2\s*Kesinleştirilmemiş mal girişi/,
    });
    expect(receipts).toHaveAttribute('href', '/inventory/goods-receipts?durum=Draft');

    expect(await screen.findByRole('link', { name: /1\s*Kesinleştirilmemiş iade/ })).toHaveAttribute(
      'href',
      '/inventory/supplier-returns?durum=Draft',
    );

    // Nothing outstanding is not a number worth a tile of its own.
    await waitFor(() =>
      expect(
        screen.queryByRole('link', { name: /Kesinleştirilmemiş ödeme/ }),
      ).not.toBeInTheDocument(),
    );
  });

  it('shows recent purchasing activity from the three real record types', async () => {
    renderWithProviders(<PurchasingWorkspacePage />, { route: '/purchasing' });

    expect(await screen.findByText('₺129.500,00')).toBeInTheDocument();
    expect(await screen.findByText('₺80.000,00')).toBeInTheDocument();
    expect(await screen.findByText('₺400,00')).toBeInTheDocument();

    // Each panel leads to the full list it summarises.
    expect(
      screen.getAllByRole('link', { name: 'Tümünü gör' }).map((link) => link.getAttribute('href')),
    ).toEqual(['/inventory/goods-receipts', '/payments', '/inventory/supplier-returns']);
  });

  it('states an empty inbox in words instead of three zeroes', async () => {
    vi.mocked(listGoodsReceipts).mockImplementation((params) =>
      Promise.resolve(isDraftCountCall(params) ? page<GoodsReceipt>([], 0) : page([receipt])),
    );
    vi.mocked(listSupplierReturns).mockImplementation((params) =>
      Promise.resolve(isDraftCountCall(params) ? page<SupplierReturn>([], 0) : page([])),
    );

    renderWithProviders(<PurchasingWorkspacePage />, { route: '/purchasing' });

    expect(await screen.findByText(/Bekleyen taslak kayıt yok/)).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: /Kesinleştirilmemiş/ })).not.toBeInTheDocument();
  });
});
