import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import type { PagedResult } from '../api/pagination';
import { renderWithProviders } from '../test/renderWithProviders';
import ProductsListPage from './ProductsListPage';
import { archiveProduct, listProducts, restoreProduct, type Product } from './productsApi';

vi.mock('./productsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./productsApi')>()),
  listProducts: vi.fn(),
  archiveProduct: vi.fn(),
  restoreProduct: vi.fn(),
}));

const listProductsMock = vi.mocked(listProducts);
const archiveProductMock = vi.mocked(archiveProduct);
const restoreProductMock = vi.mocked(restoreProduct);

const cement: Product = {
  id: '0198f2d0-0000-7000-8000-000000000301',
  code: 'CEM-42',
  name: 'Portland Çimento',
  baseUnitOfMeasureId: '0198f2d0-0000-7000-8000-000000000201',
  baseUnitOfMeasureCode: 'KG',
  barcode: '1234567890',
  isArchived: false,
  createdAtUtc: '2026-08-02T09:00:00Z',
  updatedAtUtc: '2026-08-02T09:00:00Z',
};

function page(items: Product[], totalCount = items.length): PagedResult<Product> {
  return { items, page: 1, pageSize: 20, totalCount, totalPages: 1 };
}

async function openRowMenu(user: ReturnType<typeof userEvent.setup>, code: string): Promise<void> {
  await user.click(screen.getByRole('button', { name: `${code} işlemleri` }));
}

describe('ProductsListPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it('shows Turkish list chrome and the products the API returned', async () => {
    listProductsMock.mockResolvedValue(page([cement]));

    renderWithProviders(<ProductsListPage />);

    expect(await screen.findByRole('heading', { name: 'Ürünler' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Yeni Ürün' })).toBeInTheDocument();
    expect(await screen.findByRole('link', { name: 'CEM-42' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Ürün Kodu' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Ürün Adı' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Ölçü Birimi' })).toBeInTheDocument();
    expect(screen.getByText('Portland Çimento')).toBeInTheDocument();
    expect(screen.getByText('KG')).toBeInTheDocument();
    expect(screen.getByText('1234567890')).toBeInTheDocument();
    expect(screen.getAllByText('Aktif').length).toBeGreaterThan(0);
  });

  it('shows a placeholder when a product has no barcode', async () => {
    listProductsMock.mockResolvedValue(page([{ ...cement, barcode: null }]));

    renderWithProviders(<ProductsListPage />);

    await screen.findByRole('link', { name: 'CEM-42' });

    expect(screen.getByText('—')).toBeInTheDocument();
  });

  it('shows a loading skeleton while the list is pending', () => {
    listProductsMock.mockReturnValue(new Promise(() => undefined));

    renderWithProviders(<ProductsListPage />);

    expect(screen.getByRole('status')).toHaveTextContent('Ürünler yükleniyor…');
  });

  it('shows an empty state instead of an empty table', async () => {
    listProductsMock.mockResolvedValue(page([]));

    renderWithProviders(<ProductsListPage />);

    expect(await screen.findByText('Ürün bulunamadı')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('reports a failed request', async () => {
    listProductsMock.mockRejectedValue(new ApiError(403, 'You may not view products.'));

    renderWithProviders(<ProductsListPage />);

    expect(await screen.findByRole('alert')).toHaveTextContent('You may not view products.');
  });

  it('passes the search term and archive filter to the API', async () => {
    const user = userEvent.setup();

    listProductsMock.mockResolvedValue(page([cement]));

    renderWithProviders(<ProductsListPage />);

    await screen.findByRole('link', { name: 'CEM-42' });

    await user.type(screen.getByLabelText('Ara'), 'çimento');
    await user.click(screen.getByLabelText('Arşivlenenleri Göster'));

    await waitFor(() => {
      expect(listProductsMock).toHaveBeenLastCalledWith(
        expect.objectContaining({ search: 'çimento', includeArchived: true, page: 1 }),
      );
    });
  });

  it('archives a product from the action menu only after confirmation', async () => {
    const user = userEvent.setup();

    listProductsMock.mockResolvedValue(page([cement]));
    archiveProductMock.mockResolvedValue({ ...cement, isArchived: true });

    renderWithProviders(<ProductsListPage />);

    await screen.findByRole('link', { name: 'CEM-42' });
    await openRowMenu(user, 'CEM-42');
    await user.click(screen.getByRole('menuitem', { name: 'Arşivle' }));

    expect(archiveProductMock).not.toHaveBeenCalled();
    expect(screen.getByText(/Bu ürün arşivlenecek/)).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Arşivle' }));

    await waitFor(() => {
      expect(archiveProductMock.mock.calls[0]?.[0]).toBe(cement.id);
    });
  });

  it('reports a failed archive without hiding the row', async () => {
    const user = userEvent.setup();

    listProductsMock.mockResolvedValue(page([cement]));
    archiveProductMock.mockRejectedValue(new ApiError(409, 'This product is already archived.'));

    renderWithProviders(<ProductsListPage />);

    await screen.findByRole('link', { name: 'CEM-42' });
    await openRowMenu(user, 'CEM-42');
    await user.click(screen.getByRole('menuitem', { name: 'Arşivle' }));
    await user.click(screen.getByRole('button', { name: 'Arşivle' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('This product is already archived.');
    expect(screen.getByRole('link', { name: 'CEM-42' })).toBeInTheDocument();
  });

  it('offers restore instead of archive for an archived product', async () => {
    const user = userEvent.setup();

    listProductsMock.mockResolvedValue(page([{ ...cement, isArchived: true }]));
    restoreProductMock.mockResolvedValue(cement);

    renderWithProviders(<ProductsListPage />);

    const row = (await screen.findByRole('link', { name: 'CEM-42' })).closest('tr')!;

    expect(within(row).getAllByText('Arşivlendi').length).toBeGreaterThan(0);
    await openRowMenu(user, 'CEM-42');
    expect(screen.queryByRole('menuitem', { name: 'Arşivle' })).not.toBeInTheDocument();
    expect(screen.queryByRole('menuitem', { name: 'Düzenle' })).not.toBeInTheDocument();
    expect(screen.getByRole('menuitem', { name: 'Geri Yükle' })).toBeInTheDocument();

    await user.click(screen.getByRole('menuitem', { name: 'Geri Yükle' }));
    await user.click(screen.getByRole('button', { name: 'Geri Yükle' }));

    await waitFor(() => {
      expect(restoreProductMock.mock.calls[0]?.[0]).toBe(cement.id);
    });
  });
});
