import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { renderWithProviders } from '../test/renderWithProviders';
import { getMaterialSale, postMaterialSale, reverseMaterialSale, type MaterialSale } from './materialSalesApi';
import MaterialSaleDetailPage from './MaterialSaleDetailPage';

vi.mock('./materialSalesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./materialSalesApi')>()),
  getMaterialSale: vi.fn(),
  postMaterialSale: vi.fn(),
  reverseMaterialSale: vi.fn(),
}));

const getSaleMock = vi.mocked(getMaterialSale);
const postMock = vi.mocked(postMaterialSale);
const reverseMock = vi.mocked(reverseMaterialSale);

const saleId = '0198f2d0-0000-7000-8000-000000005401';

const draftSale: MaterialSale = {
  id: saleId,
  saleNumber: 'SAL-20260807-000000005401',
  customerPartyId: '0198f2d0-0000-7000-8000-000000005402',
  customerName: 'ABC İnşaat',
  projectId: null,
  projectCode: null,
  projectName: null,
  warehouseId: '0198f2d0-0000-7000-8000-000000005403',
  warehouseCode: 'ANA-DEPO',
  warehouseName: 'Ana Depo',
  saleDate: '2026-08-07',
  externalReference: null,
  note: null,
  status: 'Draft',
  totalAmount: 400,
  cashAmount: 0,
  creditAmount: 400,
  financialAccountId: null,
  financialAccountName: null,
  totalCost: 0,
  customerReceivableId: null,
  customerCollectionId: null,
  createdAtUtc: '2026-08-07T09:00:00Z',
  updatedAtUtc: '2026-08-07T09:00:00Z',
  postedAtUtc: null,
  reversedAtUtc: null,
  lines: [
    {
      id: '0198f2d0-0000-7000-8000-000000005404',
      productId: '0198f2d0-0000-7000-8000-000000005405',
      productCode: 'CEM-42',
      productName: 'Portland Cement',
      unitOfMeasureId: '0198f2d0-0000-7000-8000-000000005406',
      unitOfMeasureCode: 'KG',
      quantityScale: 0,
      quantity: 10,
      unitPrice: 40,
      lineTotal: 400,
      unitCost: null,
      lineCost: null,
      alreadyReturnedQuantity: 0,
      remainingReturnableQuantity: 0,
    },
  ],
};

const postedSale: MaterialSale = {
  ...draftSale,
  status: 'Posted',
  totalCost: 100,
  customerReceivableId: '0198f2d0-0000-7000-8000-000000005407',
  postedAtUtc: '2026-08-07T10:00:00Z',
  lines: [{ ...draftSale.lines[0]!, unitCost: 10, lineCost: 100, remainingReturnableQuantity: 10 }],
};

describe('MaterialSaleDetailPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it('shows Edit and Post for a draft sale, not Reverse', async () => {
    getSaleMock.mockResolvedValue(draftSale);

    renderWithProviders(<MaterialSaleDetailPage />, {
      route: `/inventory/material-sales/${saleId}`,
      path: '/inventory/material-sales/:id',
    });

    expect(await screen.findByText(/Malzeme Satışı ·/)).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'ABC İnşaat' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Düzenle' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Kesinleştir' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Ters Çevir' })).not.toBeInTheDocument();
  });

  it('posts a draft sale after confirmation', async () => {
    const user = userEvent.setup();
    getSaleMock.mockResolvedValue(draftSale);
    postMock.mockResolvedValue(postedSale);

    renderWithProviders(<MaterialSaleDetailPage />, {
      route: `/inventory/material-sales/${saleId}`,
      path: '/inventory/material-sales/:id',
    });

    await user.click(await screen.findByRole('button', { name: 'Kesinleştir' }));
    await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Satışı Kesinleştir' }));

    await waitFor(() => {
      expect(postMock).toHaveBeenCalledWith(saleId);
    });
  });

  it('shows the return link and Reverse for a posted sale', async () => {
    getSaleMock.mockResolvedValue(postedSale);

    renderWithProviders(<MaterialSaleDetailPage />, {
      route: `/inventory/material-sales/${saleId}`,
      path: '/inventory/material-sales/:id',
    });

    expect(await screen.findByRole('button', { name: 'Ters Çevir' })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Düzenle' })).not.toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Müşteri İadesi Oluştur' })).toHaveAttribute(
      'href',
      `/inventory/customer-returns/new?materialSaleId=${saleId}`,
    );
  });

  it('reverses a posted sale and surfaces a server conflict in the dialog', async () => {
    const user = userEvent.setup();
    getSaleMock.mockResolvedValue(postedSale);
    reverseMock.mockRejectedValue(new ApiError(409, 'Alacağa bağlı tahsilatlar ters çevrilmeden satış ters çevrilemez.'));

    renderWithProviders(<MaterialSaleDetailPage />, {
      route: `/inventory/material-sales/${saleId}`,
      path: '/inventory/material-sales/:id',
    });

    await user.click(await screen.findByRole('button', { name: 'Ters Çevir' }));
    const dialog = screen.getByRole('alertdialog');
    await user.click(within(dialog).getByRole('button', { name: 'Ters Çevir' }));

    expect(
      await within(dialog).findByText('Alacağa bağlı tahsilatlar ters çevrilmeden satış ters çevrilemez.'),
    ).toBeInTheDocument();
  });
});
