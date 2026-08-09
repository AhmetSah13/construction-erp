import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { renderWithProviders } from '../test/renderWithProviders';
import { createCustomerReturn } from './customerReturnsApi';
import CustomerReturnFormPage from './CustomerReturnFormPage';
import { getMaterialSale, listMaterialSales, type MaterialSale } from './materialSalesApi';

vi.mock('./materialSalesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./materialSalesApi')>()),
  listMaterialSales: vi.fn(),
  getMaterialSale: vi.fn(),
}));

vi.mock('./customerReturnsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./customerReturnsApi')>()),
  createCustomerReturn: vi.fn(),
}));

const listSalesMock = vi.mocked(listMaterialSales);
const getSaleMock = vi.mocked(getMaterialSale);
const createReturnMock = vi.mocked(createCustomerReturn);

const postedSale: MaterialSale = {
  id: '0198f2d0-0000-7000-8000-000000008201',
  saleNumber: 'SAL-20260807-000000008201',
  customerPartyId: '0198f2d0-0000-7000-8000-000000008202',
  customerName: 'ABC İnşaat',
  projectId: null,
  projectCode: null,
  projectName: null,
  warehouseId: '0198f2d0-0000-7000-8000-000000008203',
  warehouseCode: 'ANA-DEPO',
  warehouseName: 'Ana Depo',
  saleDate: '2026-08-07',
  externalReference: null,
  note: null,
  status: 'Posted',
  totalAmount: 400,
  cashAmount: 0,
  creditAmount: 400,
  financialAccountId: null,
  financialAccountName: null,
  totalCost: 100,
  customerReceivableId: '0198f2d0-0000-7000-8000-000000008204',
  customerCollectionId: null,
  createdAtUtc: '2026-08-07T09:00:00Z',
  updatedAtUtc: '2026-08-07T09:00:00Z',
  postedAtUtc: '2026-08-07T10:00:00Z',
  reversedAtUtc: null,
  lines: [
    {
      id: '0198f2d0-0000-7000-8000-000000008205',
      productId: '0198f2d0-0000-7000-8000-000000008206',
      productCode: 'CEM-42',
      productName: 'Portland Cement',
      unitOfMeasureId: '0198f2d0-0000-7000-8000-000000008207',
      unitOfMeasureCode: 'KG',
      quantityScale: 0,
      quantity: 10,
      unitPrice: 40,
      lineTotal: 400,
      unitCost: 10,
      lineCost: 100,
      alreadyReturnedQuantity: 0,
      remainingReturnableQuantity: 10,
    },
  ],
};

function page<T>(items: T[]) {
  return { items, page: 1, pageSize: 200, totalCount: items.length, totalPages: 1 };
}

describe('CustomerReturnFormPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    listSalesMock.mockResolvedValue(page([postedSale]));
    getSaleMock.mockResolvedValue(postedSale);
  });

  it('submits a sale line and quantity after selecting the source sale', async () => {
    const user = userEvent.setup();
    createReturnMock.mockResolvedValue({
      id: '0198f2d0-0000-7000-8000-000000008208',
      returnNumber: 'CRT-20260808-000000008208',
      materialSaleId: postedSale.id,
      saleNumber: postedSale.saleNumber,
      customerPartyId: postedSale.customerPartyId,
      customerName: postedSale.customerName,
      warehouseId: postedSale.warehouseId,
      warehouseCode: postedSale.warehouseCode,
      warehouseName: postedSale.warehouseName,
      returnDate: '2026-08-08',
      note: null,
      status: 'Draft',
      creditedTotal: 0,
      creditedCostTotal: 0,
      createdAtUtc: '2026-08-08T09:00:00Z',
      updatedAtUtc: '2026-08-08T09:00:00Z',
      postedAtUtc: null,
      reversedAtUtc: null,
      lines: [],
    });

    renderWithProviders(<CustomerReturnFormPage />);

    expect(await screen.findByRole('option', { name: `${postedSale.saleNumber} · ${postedSale.customerName}` })).toBeInTheDocument();
    await user.selectOptions(screen.getByLabelText('Malzeme Satışı *'), postedSale.id);

    const lineOption = await screen.findByRole('option', { name: /CEM-42 - Portland Cement/ });
    await user.selectOptions(screen.getByLabelText('Satış Satırı *'), lineOption);
    await user.type(screen.getByLabelText('Miktar *'), '2');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(createReturnMock).toHaveBeenCalledWith({
        materialSaleId: postedSale.id,
        returnDate: expect.any(String),
        note: null,
        lines: [{ materialSaleLineId: postedSale.lines[0]!.id, quantity: 2 }],
      });
    });
  });
});
