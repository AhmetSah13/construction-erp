import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { renderWithProviders } from '../test/renderWithProviders';
import { getCustomerReturn, postCustomerReturn, reverseCustomerReturn, type CustomerReturn } from './customerReturnsApi';
import CustomerReturnDetailPage from './CustomerReturnDetailPage';

vi.mock('./customerReturnsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./customerReturnsApi')>()),
  getCustomerReturn: vi.fn(),
  postCustomerReturn: vi.fn(),
  reverseCustomerReturn: vi.fn(),
}));

const getReturnMock = vi.mocked(getCustomerReturn);
const postMock = vi.mocked(postCustomerReturn);
const reverseMock = vi.mocked(reverseCustomerReturn);

const returnId = '0198f2d0-0000-7000-8000-000000006401';

const draftReturn: CustomerReturn = {
  id: returnId,
  returnNumber: 'CRT-20260808-000000006401',
  materialSaleId: '0198f2d0-0000-7000-8000-000000006402',
  saleNumber: 'SAL-20260807-000000006402',
  customerPartyId: '0198f2d0-0000-7000-8000-000000006403',
  customerName: 'ABC İnşaat',
  warehouseId: '0198f2d0-0000-7000-8000-000000006404',
  warehouseCode: 'ANA-DEPO',
  warehouseName: 'Ana Depo',
  returnDate: '2026-08-08',
  note: null,
  status: 'Draft',
  creditedTotal: 0,
  creditedCostTotal: 0,
  createdAtUtc: '2026-08-08T09:00:00Z',
  updatedAtUtc: '2026-08-08T09:00:00Z',
  postedAtUtc: null,
  reversedAtUtc: null,
  lines: [
    {
      id: '0198f2d0-0000-7000-8000-000000006405',
      materialSaleLineId: '0198f2d0-0000-7000-8000-000000006406',
      productId: '0198f2d0-0000-7000-8000-000000006407',
      productCode: 'CEM-42',
      productName: 'Portland Cement',
      unitOfMeasureId: '0198f2d0-0000-7000-8000-000000006408',
      unitOfMeasureCode: 'KG',
      quantityScale: 0,
      soldQuantity: 10,
      alreadyReturnedQuantity: 0,
      remainingReturnableQuantity: 10,
      quantity: 2,
      unitPrice: 40,
      unitCost: 10,
      creditedAmount: null,
      creditedCost: null,
    },
  ],
};

const postedReturn: CustomerReturn = {
  ...draftReturn,
  status: 'Posted',
  creditedTotal: 80,
  creditedCostTotal: 20,
  postedAtUtc: '2026-08-08T10:00:00Z',
  lines: [{ ...draftReturn.lines[0]!, creditedAmount: 80, creditedCost: 20 }],
};

describe('CustomerReturnDetailPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it('shows Edit and Post for a draft return, not Reverse', async () => {
    getReturnMock.mockResolvedValue(draftReturn);

    renderWithProviders(<CustomerReturnDetailPage />, {
      route: `/inventory/customer-returns/${returnId}`,
      path: '/inventory/customer-returns/:id',
    });

    expect(await screen.findByText(/Müşteri İadesi ·/)).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'ABC İnşaat' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Düzenle' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Kesinleştir' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Ters Çevir' })).not.toBeInTheDocument();
  });

  it('posts a draft return after confirmation', async () => {
    const user = userEvent.setup();
    getReturnMock.mockResolvedValue(draftReturn);
    postMock.mockResolvedValue(postedReturn);

    renderWithProviders(<CustomerReturnDetailPage />, {
      route: `/inventory/customer-returns/${returnId}`,
      path: '/inventory/customer-returns/:id',
    });

    await user.click(await screen.findByRole('button', { name: 'Kesinleştir' }));
    await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'İadeyi Kesinleştir' }));

    await waitFor(() => {
      expect(postMock).toHaveBeenCalledWith(returnId);
    });
  });

  it('reverses a posted return and surfaces a server conflict in the dialog', async () => {
    const user = userEvent.setup();
    getReturnMock.mockResolvedValue(postedReturn);
    reverseMock.mockRejectedValue(new ApiError(409, 'Bu müşteri iadesi daha önce ters çevrilmiş.'));

    renderWithProviders(<CustomerReturnDetailPage />, {
      route: `/inventory/customer-returns/${returnId}`,
      path: '/inventory/customer-returns/:id',
    });

    await user.click(await screen.findByRole('button', { name: 'Ters Çevir' }));
    const dialog = screen.getByRole('alertdialog');
    await user.click(within(dialog).getByRole('button', { name: 'Ters Çevir' }));

    expect(await within(dialog).findByText('Bu müşteri iadesi daha önce ters çevrilmiş.')).toBeInTheDocument();
  });
});
