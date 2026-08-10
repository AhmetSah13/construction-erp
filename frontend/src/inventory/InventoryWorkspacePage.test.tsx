import { screen, waitFor, within } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { renderWithProviders } from '../test/renderWithProviders';
import InventoryWorkspacePage from './InventoryWorkspacePage';
import {
  getStockValuationStatus,
  listStockMovements,
  listStockOnHand,
  listStockValue,
  type StockMovement,
  type StockOnHand,
  type StockValue,
} from './stockApi';

vi.mock('./stockApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./stockApi')>()),
  listStockOnHand: vi.fn(),
  listStockValue: vi.fn(),
  getStockValuationStatus: vi.fn(),
  listStockMovements: vi.fn(),
}));

const cement: StockOnHand = {
  productId: '0198f2d0-0000-7000-8000-00000000a001',
  productCode: 'CIM-001',
  productName: 'Çimento 50kg',
  unitOfMeasureId: '0198f2d0-0000-7000-8000-00000000b001',
  unitOfMeasureCode: 'TORBA',
  quantityScale: 0,
  warehouseId: '0198f2d0-0000-7000-8000-00000000c001',
  warehouseCode: 'ANA-DEPO',
  warehouseName: 'Ana Depo',
  onHandQuantity: 350,
};

const brick: StockOnHand = {
  ...cement,
  productId: '0198f2d0-0000-7000-8000-00000000a002',
  productCode: 'TUGLA-001',
  productName: 'Delikli Tuğla',
  unitOfMeasureCode: 'ADET',
  warehouseId: '0198f2d0-0000-7000-8000-00000000c002',
  warehouseCode: 'SANTIYE-1',
  warehouseName: 'Şantiye Deposu',
  onHandQuantity: 3000,
};

const cementValue: StockValue = {
  ...cement,
  onHandValue: 26_250,
  currency: 'TRY',
  averageUnitCost: 75,
};

const brickValue: StockValue = {
  ...brick,
  onHandValue: 12_000,
  currency: 'TRY',
  averageUnitCost: 4,
};

const issue: StockMovement = {
  id: '0198f2d0-0000-7000-8000-00000000d001',
  productId: brick.productId,
  productCode: brick.productCode,
  productName: brick.productName,
  unitOfMeasureId: brick.unitOfMeasureId,
  unitOfMeasureCode: 'ADET',
  warehouseId: brick.warehouseId,
  warehouseCode: brick.warehouseCode,
  warehouseName: brick.warehouseName,
  signedQuantity: -2000,
  kind: 'ProjectIssue',
  sourceType: 'ProjectIssue',
  sourceDocumentId: '0198f2d0-0000-7000-8000-00000000e001',
  sourceLineId: '0198f2d0-0000-7000-8000-00000000e002',
  sourceLeg: 'Primary',
  documentDate: '2026-08-10',
  postedAtUtc: '2026-08-10T10:22:24Z',
  reversalOfStockMovementId: null,
};

const receipt: StockMovement = {
  ...issue,
  id: '0198f2d0-0000-7000-8000-00000000d002',
  productId: cement.productId,
  productName: cement.productName,
  unitOfMeasureCode: 'TORBA',
  signedQuantity: 500,
  kind: 'Purchase',
  sourceType: 'PurchaseReceipt',
  sourceDocumentId: '0198f2d0-0000-7000-8000-00000000e003',
  documentDate: '2026-08-09',
};

function movementPage(items: readonly StockMovement[]) {
  return { items: [...items], page: 1, pageSize: 8, totalCount: items.length, totalPages: 1 };
}

describe('InventoryWorkspacePage', () => {
  beforeEach(() => {
    vi.resetAllMocks();

    vi.mocked(listStockOnHand).mockResolvedValue([cement, brick]);
    vi.mocked(listStockValue).mockResolvedValue([cementValue, brickValue]);
    vi.mocked(getStockValuationStatus).mockResolvedValue({
      isActivated: true,
      activeOpeningId: '0198f2d0-0000-7000-8000-00000000f001',
      activeOpeningNumber: 'SDA-20260810-000000000001',
      cutoverAtUtc: '2026-08-10T00:00:00Z',
    });
    vi.mocked(listStockMovements).mockResolvedValue(movementPage([issue, receipt]));
  });

  it('opens on what is in the warehouse, with one dominant action', async () => {
    renderWithProviders(<InventoryWorkspacePage />, { route: '/inventory' });

    expect(screen.getByRole('heading', { level: 2, name: 'Stok & Depo' })).toBeInTheDocument();

    expect(await screen.findByRole('link', { name: /Projeye Malzeme Çıkışı/ })).toHaveAttribute(
      'href',
      '/inventory/project-material-issues/new',
    );
    expect(screen.getByRole('link', { name: 'Stok Düzeltmesi' })).toHaveAttribute(
      'href',
      '/inventory/adjustments/new',
    );
  });

  /**
   * `on-hand` is returned whole rather than a page at a time, so a count over it
   * is a company figure. The row itself answers "how much is left, and where".
   */
  it('shows current stock per product and warehouse', async () => {
    renderWithProviders(<InventoryWorkspacePage />, { route: '/inventory' });

    const row = (await screen.findByRole('link', { name: 'Çimento 50kg' })).closest('tr');

    expect(row).not.toBeNull();
    expect(within(row!).getByText('Ana Depo')).toBeInTheDocument();
    expect(within(row!).getByText('350')).toBeInTheDocument();
    expect(within(row!).getByText('TORBA')).toBeInTheDocument();

    // Thousands are grouped the way the reader writes them, and a whole unit
    // never grows decimals it does not have.
    expect(screen.getByText('3.000')).toBeInTheDocument();

    // Both counts are taken over the whole list, so they can be stated plainly.
    expect(screen.getByText('Stokta ürün çeşidi')).toBeInTheDocument();
    expect(screen.getByText('Stok bulunan depo')).toBeInTheDocument();
    expect(screen.getAllByText('2')).toHaveLength(2);
  });

  it('states stock value only once the company values its stock', async () => {
    renderWithProviders(<InventoryWorkspacePage />, { route: '/inventory' });

    // The total is summed over every row the server returned, not over a page.
    expect(await screen.findByText('₺38.250,00')).toBeInTheDocument();
    expect(screen.getByText('₺26.250,00')).toBeInTheDocument();
    expect(screen.getByText('Stok Değeri')).toBeInTheDocument();
  });

  it('drops the value column entirely when valuation has not been activated', async () => {
    vi.mocked(getStockValuationStatus).mockResolvedValue({
      isActivated: false,
      activeOpeningId: null,
      activeOpeningNumber: null,
      cutoverAtUtc: null,
    });

    renderWithProviders(<InventoryWorkspacePage />, { route: '/inventory' });

    expect(await screen.findByRole('link', { name: 'Çimento 50kg' })).toBeInTheDocument();

    // A column of zeroes would read as "worthless" rather than "not started".
    await waitFor(() => expect(listStockValue).not.toHaveBeenCalled());
    expect(screen.queryByText('Stok Değeri')).not.toBeInTheDocument();
    expect(screen.queryByText('Depodaki stokun değeri')).not.toBeInTheDocument();
  });

  it('names each recent movement in the words of the screen that caused it', async () => {
    renderWithProviders(<InventoryWorkspacePage />, { route: '/inventory' });

    expect(await screen.findByText('Projeye çıkış · 2026-08-10')).toBeInTheDocument();
    expect(screen.getByText('Mal girişi · 2026-08-09')).toBeInTheDocument();

    // Out of the warehouse reads as a subtraction, and leads to its own record.
    expect(screen.getByText(/−2\.000 ADET/)).toBeInTheDocument();
    expect(screen.getByText(/\+500 TORBA/)).toBeInTheDocument();

    // The stock table links the same product name to the product itself, so the
    // movement's link says which record it opens.
    expect(
      screen.getByRole('link', { name: 'Delikli Tuğla — Projeye çıkış kaydı' }),
    ).toHaveAttribute('href', `/inventory/project-material-issues/${issue.sourceDocumentId}`);
  });

  it('sends a reader with no stock yet to the opening screen', async () => {
    vi.mocked(listStockOnHand).mockResolvedValue([]);
    vi.mocked(listStockValue).mockResolvedValue([]);

    renderWithProviders(<InventoryWorkspacePage />, { route: '/inventory' });

    expect(await screen.findByText('Depoda malzeme görünmüyor')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Açılış Stoku Gir' })).toHaveAttribute(
      'href',
      '/inventory/opening-stock/new',
    );
  });

  it('keeps the stock table readable when the recent movements fail', async () => {
    vi.mocked(listStockMovements).mockRejectedValue(new Error('sunucuya ulaşılamadı'));

    renderWithProviders(<InventoryWorkspacePage />, { route: '/inventory' });

    expect(await screen.findByText('Stok hareketleri yüklenemedi')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Çimento 50kg' })).toBeInTheDocument();
  });

  it('offers the setup screens without letting them compete with the stock', async () => {
    renderWithProviders(<InventoryWorkspacePage />, { route: '/inventory' });

    const links = await screen.findAllByRole('link');
    const hrefs = links.map((link) => link.getAttribute('href'));

    for (const to of [
      '/inventory/products',
      '/inventory/warehouses',
      '/inventory/units-of-measure',
      '/inventory/opening-stock',
      '/inventory/import',
    ]) {
      expect(hrefs, to).toContain(to);
    }
  });
});
