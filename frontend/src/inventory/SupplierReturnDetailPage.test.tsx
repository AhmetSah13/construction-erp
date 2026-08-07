import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { renderWithProviders } from '../test/renderWithProviders';
import {
  getSupplierReturn,
  postSupplierReturn,
  reverseSupplierReturn,
  type SupplierReturn,
} from './supplierReturnsApi';
import SupplierReturnDetailPage from './SupplierReturnDetailPage';

vi.mock('./supplierReturnsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./supplierReturnsApi')>()),
  getSupplierReturn: vi.fn(),
  postSupplierReturn: vi.fn(),
  reverseSupplierReturn: vi.fn(),
}));

const getSupplierReturnMock = vi.mocked(getSupplierReturn);
const postMock = vi.mocked(postSupplierReturn);
const reverseMock = vi.mocked(reverseSupplierReturn);

const returnId = '0198f2d0-0000-7000-8000-000000001001';

const postedReturn: SupplierReturn = {
  id: returnId,
  returnNumber: 'SR-20260802-000000001001',
  goodsReceiptId: '0198f2d0-0000-7000-8000-000000001002',
  goodsReceiptNumber: 'GR-20260801-000000001002',
  supplierPartyId: '0198f2d0-0000-7000-8000-000000001003',
  supplierDisplayName: 'Anadolu Yapı',
  warehouseId: '0198f2d0-0000-7000-8000-000000001004',
  warehouseCode: 'ANA-DEPO',
  warehouseName: 'Ana Depo',
  returnDate: '2026-08-02',
  currency: 'TRY',
  externalReference: null,
  note: null,
  status: 'Posted',
  // The server total is the sum of allocated credits, not quantity x unitPrice.
  totalAmount: 1_499.99,
  createdAtUtc: '2026-08-02T09:00:00Z',
  updatedAtUtc: '2026-08-02T09:00:00Z',
  postedAtUtc: '2026-08-02T10:00:00Z',
  reversedAtUtc: null,
  lines: [
    {
      id: '0198f2d0-0000-7000-8000-000000001005',
      goodsReceiptLineId: '0198f2d0-0000-7000-8000-000000001006',
      productId: '0198f2d0-0000-7000-8000-000000001007',
      productCode: 'CEM-42',
      productName: 'Portland Cement',
      unitOfMeasureId: '0198f2d0-0000-7000-8000-000000001008',
      unitOfMeasureCode: 'KG',
      quantityScale: 6,
      receivedQuantity: 100,
      alreadyReturnedQuantity: 60,
      remainingReturnableQuantity: 25,
      quantity: 15,
      unitPrice: 100,
      // Residual-allocated credit (ADR-011 INV-05C), deliberately not 15 * 100 = 1500.
      lineTotal: 1_499.99,
    },
  ],
};

const draftReturn: SupplierReturn = { ...postedReturn, status: 'Draft', postedAtUtc: null };

describe('SupplierReturnDetailPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it('shows Edit and Post for a draft return, not Reverse', async () => {
    getSupplierReturnMock.mockResolvedValue(draftReturn);

    renderWithProviders(<SupplierReturnDetailPage />, {
      route: `/inventory/supplier-returns/${returnId}`,
      path: '/inventory/supplier-returns/:id',
    });

    expect(await screen.findByText('Tedarikçi İadesi Detayı')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Düzenle' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Kesinleştir' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Ters Çevir' })).not.toBeInTheDocument();
    expect(screen.getAllByText('Gösterge Tutar').length).toBe(2);
  });

  it('renders the server-allocated credited amount for a posted line, not a client recalculation', async () => {
    getSupplierReturnMock.mockResolvedValue(postedReturn);

    renderWithProviders(<SupplierReturnDetailPage />, {
      route: `/inventory/supplier-returns/${returnId}`,
      path: '/inventory/supplier-returns/:id',
    });

    expect(await screen.findByRole('button', { name: 'Ters Çevir' })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Düzenle' })).not.toBeInTheDocument();
    expect(screen.getByText('Toplam Kredi')).toBeInTheDocument();
    expect(screen.getByText('Kredi Tutarı')).toBeInTheDocument();
    // ₺1.499,99 appears for both the document total and the line credit; both must
    // come from the server field, never quantity (15) x unitPrice (100) = ₺1.500,00.
    expect(screen.getAllByText('₺1.499,99').length).toBe(2);
    expect(screen.queryByText('₺1.500,00')).not.toBeInTheDocument();
  });

  it('posts a draft return after confirmation', async () => {
    const user = userEvent.setup();
    getSupplierReturnMock.mockResolvedValue(draftReturn);
    postMock.mockResolvedValue(postedReturn);

    renderWithProviders(<SupplierReturnDetailPage />, {
      route: `/inventory/supplier-returns/${returnId}`,
      path: '/inventory/supplier-returns/:id',
    });

    await user.click(await screen.findByRole('button', { name: 'Kesinleştir' }));
    await user.click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'İadeyi Kesinleştir' }),
    );

    await waitFor(() => {
      expect(postMock).toHaveBeenCalledWith(returnId);
    });
  });

  it('reverses a posted return after confirmation', async () => {
    const user = userEvent.setup();
    getSupplierReturnMock.mockResolvedValue(postedReturn);
    reverseMock.mockResolvedValue({ ...postedReturn, status: 'Reversed' });

    renderWithProviders(<SupplierReturnDetailPage />, {
      route: `/inventory/supplier-returns/${returnId}`,
      path: '/inventory/supplier-returns/:id',
    });

    await user.click(await screen.findByRole('button', { name: 'Ters Çevir' }));
    await user.click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Ters Çevir' }),
    );

    await waitFor(() => {
      expect(reverseMock).toHaveBeenCalledWith(returnId);
    });
  });
});
